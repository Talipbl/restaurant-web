using Restaurant.Shared.Enums;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// Bir şubenin (OrganizationUnit) stok etkili işlemlere kapalı olup olmadığını tutan,
    /// modüller arası paylaşılan tek doğruluk kaynağı.
    /// <para>
    /// Bilinçli olarak <see cref="Organizations.IMultiOrganizationUnit"/> implemente ETMEZ: bu bir
    /// görünürlük verisi değil, guard kaynağıdır. Şube query filter'ı uygulansaydı erişilemeyen
    /// şubenin satırı sorgudan düşer, guard "donmuş değil" sonucuna varır ve kontrol sessizce
    /// fail-open olurdu. Yetki zaten çağıran taraftaki OU-filtreli aggregate'ten (StockCount,
    /// Order, Ingredient) geliyor. PK'nın kendisi şube kimliği olduğundan ayrı bir
    /// OrganizationUnitId sütunu da gerekmez - satır silinmez, yalnızca dondurulur/çözülür.
    /// </para>
    /// </summary>
    public class BranchOperationState : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public Guid? TenantId { get; private set; }

        /// <summary>Id'nin takma adı - okunabilirlik için. Ayrı bir sütun değildir.</summary>
        public Guid OrganizationUnitId => Id;

        public bool IsStockFrozen { get; private set; }

        public BranchFreezeReason? FrozenReason { get; private set; }

        public Guid? FrozenReferenceId { get; private set; }

        public DateTime? FrozenAt { get; private set; }

        public Guid? FrozenByUserId { get; private set; }

        protected BranchOperationState()
        {
        }

        public BranchOperationState(Guid organizationUnitId) : base(organizationUnitId)
        {
        }

        /// <summary>Zaten donmuş bir şube - farklı bir sebeple bile - ikinci kez dondurulamaz.</summary>
        public void Freeze(BranchFreezeReason reason, Guid? referenceId, Guid frozenByUserId, DateTime frozenAt)
        {
            if (IsStockFrozen)
            {
                throw new BusinessException(SharedErrorCodes.BranchAlreadyFrozen)
                    .WithData("OrganizationUnitId", OrganizationUnitId);
            }

            IsStockFrozen = true;
            FrozenReason = reason;
            FrozenReferenceId = referenceId;
            FrozenAt = frozenAt;
            FrozenByUserId = frozenByUserId;
        }

        /// <summary>
        /// Yalnızca dondurmayı KOYAN akış çözebilir. <see cref="Freeze"/> "zaten donmuş" diye
        /// reddettiğinden aynı anda tek sahip vardır; sahiplik kontrolü olmasaydı ileride eklenecek
        /// ikinci bir sebep (bakım, geçici kapanış) başkasının donmasını sessizce kaldırırdı.
        /// Eski satırlarda <see cref="FrozenReferenceId"/> boş olabildiğinden referans yalnızca
        /// doluysa karşılaştırılır.
        /// </summary>
        public void Unfreeze(BranchFreezeReason expectedReason, Guid? expectedReferenceId)
        {
            if (IsStockFrozen &&
                (FrozenReason != expectedReason ||
                 (FrozenReferenceId.HasValue && FrozenReferenceId != expectedReferenceId)))
            {
                throw new BusinessException(SharedErrorCodes.BranchFreezeOwnerMismatch)
                    .WithData("OrganizationUnitId", OrganizationUnitId)
                    .WithData("FrozenReason", FrozenReason)
                    .WithData("FrozenReferenceId", FrozenReferenceId)
                    .WithData("ExpectedReason", expectedReason)
                    .WithData("ExpectedReferenceId", expectedReferenceId);
            }

            IsStockFrozen = false;
            FrozenReason = null;
            FrozenReferenceId = null;
            FrozenAt = null;
            FrozenByUserId = null;
        }

        /* ========================================
         * KUTU GEÇİŞ KİLİDİ (bkz. REST-319)
         * ======================================== */

        /// <summary>
        /// Şubenin yazma otoritesi kutuya devredilirken bulut yazmalarını kapatan kilit.
        ///
        /// <para>
        /// <see cref="IsStockFrozen"/>'dan <b>AYRI</b>dır ve bu bilinçlidir: stok dondurma yalnız
        /// stok etkili işlemleri kapatır (sayım sürerken satış devam eder), cutover ise şubeye ait
        /// <b>her</b> yazmayı kapatmak zorundadır — paket hazırlanırken düşen bir sipariş, baseline
        /// ile final delta arasında kaybolurdu. Aynı alanı iki amaç için kullanmak, sayımın
        /// cutover'ı ya da cutover'ın sayımı sessizce çözmesine yol açardı.
        /// </para>
        /// </summary>
        public DateTime? CutoverLockedAt { get; private set; }

        /// <summary>Kilidi hangi kutu geçişi için koyduğumuz; yanlış kutunun çözmesini engeller.</summary>
        public Guid? CutoverBranchBoxId { get; private set; }

        public Guid? CutoverLockedByUserId { get; private set; }

        public bool IsCutoverLocked => CutoverLockedAt.HasValue;

        /// <summary>
        /// Geçiş kilidini koyar. Aynı kutu için tekrar çağrılması <b>zararsızdır</b> (idempotent):
        /// paket üretimi yeniden denenebilir bir işlemdir ve her denemede kilidi reddetmek,
        /// yarıda kalmış bir geçişi kurtarılamaz hâle getirirdi.
        /// </summary>
        public void LockForCutover(Guid branchBoxId, Guid lockedByUserId, DateTime now)
        {
            if (IsCutoverLocked && CutoverBranchBoxId != branchBoxId)
            {
                throw new BusinessException(SharedErrorCodes.BranchCutoverLockedByAnotherBox)
                    .WithData("OrganizationUnitId", OrganizationUnitId)
                    .WithData("CutoverBranchBoxId", CutoverBranchBoxId)
                    .WithData("RequestedBranchBoxId", branchBoxId);
            }

            CutoverLockedAt = now;
            CutoverBranchBoxId = branchBoxId;
            CutoverLockedByUserId = lockedByUserId;
        }

        /// <summary>
        /// Geçiş kilidini kaldırır. Kilidi KOYAN kutu dışında kimse çözemez — geçiş iptal
        /// edildiğinde ya da aktivasyon tamamlandığında çağrılır.
        /// </summary>
        public void ReleaseCutoverLock(Guid branchBoxId)
        {
            if (IsCutoverLocked && CutoverBranchBoxId != branchBoxId)
            {
                throw new BusinessException(SharedErrorCodes.BranchCutoverLockedByAnotherBox)
                    .WithData("OrganizationUnitId", OrganizationUnitId)
                    .WithData("CutoverBranchBoxId", CutoverBranchBoxId)
                    .WithData("RequestedBranchBoxId", branchBoxId);
            }

            CutoverLockedAt = null;
            CutoverBranchBoxId = null;
            CutoverLockedByUserId = null;
        }

        /* ========================================
         * ŞUBENİN SAHİBİ ve KURTARMA (bkz. REST-321)
         * ======================================== */

        /// <summary>
        /// Şubenin yazma otoritesini elinde tutan kutu. Null ise otorite buluttadır.
        ///
        /// <para>
        /// <b>Kutu kaydındaki <c>Status == Active</c> bunun yerine geçmez:</b> "şubenin sahibi kim"
        /// sorusu şube tarafında, guard'ın tek sorguyla cevaplayabileceği yerde durmalıdır. Aksi
        /// hâlde her yazma yolu Devices modülüne bağımlı olurdu ve Shared, Devices'i bilmez.
        /// </para>
        /// </summary>
        public Guid? ActiveBranchBoxId { get; private set; }

        public DateTime? BranchAuthorityActivatedAt { get; private set; }

        /// <summary>
        /// Acil iptalden sonra şubenin kurtarma beklediği an. Dolu olduğu sürece bulut yazması
        /// açılmaz ve yeni kutu aktive edilemez.
        /// </summary>
        public DateTime? RecoveryRequiredAt { get; private set; }

        /// <summary>Kurtarma gerekçesi; zorunludur ve sır taşımaz.</summary>
        public string? RecoveryReason { get; private set; }

        public bool IsAuthorityHeldByBox => ActiveBranchBoxId.HasValue;

        public bool IsRecoveryRequired => RecoveryRequiredAt.HasValue;

        /// <summary>
        /// Yazma otoritesini kutuya devreder. Aktivasyonla <b>aynı iş biriminde</b> çağrılır:
        /// kutu <c>Active</c> olup satır yazılmazsa şube iki yazarlı bir ara duruma düşerdi.
        ///
        /// <para>
        /// Kurtarma bekleyen şubede reddedilir (kabul kriteri 6) — önceki kutu hâlâ satıyor
        /// olabilir ve ikinci bir kutuyu aktive etmek tam da kaçındığımız durumu üretir.
        /// </para>
        /// </summary>
        public void AssignBranchAuthority(Guid branchBoxId, DateTime now)
        {
            if (IsRecoveryRequired)
            {
                throw new BusinessException(SharedErrorCodes.BranchRecoveryRequired)
                    .WithData("OrganizationUnitId", OrganizationUnitId)
                    .WithData("RecoveryRequiredAt", RecoveryRequiredAt);
            }

            if (IsAuthorityHeldByBox && ActiveBranchBoxId != branchBoxId)
            {
                throw new BusinessException(SharedErrorCodes.BranchAuthorityHeldByBox)
                    .WithData("OrganizationUnitId", OrganizationUnitId)
                    .WithData("ActiveBranchBoxId", ActiveBranchBoxId)
                    .WithData("RequestedBranchBoxId", branchBoxId);
            }

            ActiveBranchBoxId = branchBoxId;
            BranchAuthorityActivatedAt = now;
        }

        /// <summary>
        /// Acil iptal: kutunun otoritesi kayda alınmaz olur, ama <b>bulut yazması açılmaz</b> —
        /// şube kurtarma bekler. Buluttaki düğme tek başına şubeyi durdurmaz: kutu açık iş
        /// gününü kapatana kadar satmaya devam edebilir (bkz. ADR.md, REST-321 kararı).
        /// </summary>
        public void RequireRecovery(string reason, DateTime now)
        {
            ActiveBranchBoxId = null;
            BranchAuthorityActivatedAt = null;

            RecoveryRequiredAt = now;
            RecoveryReason = Check.NotNullOrWhiteSpace(
                reason, nameof(reason), BranchOperationStateConsts.MaxRecoveryReasonLength);
        }

        /// <summary>
        /// Kurtarmanın tamamlandığını kaydeder; bulut yazması ancak burada açılır. Ayrı ve
        /// denetlenen bir işlemdir: "kutu gerçekten durdu mu" sorusunu yalnız insan cevaplayabilir.
        /// </summary>
        public void CompleteRecovery()
        {
            if (!IsRecoveryRequired)
            {
                throw new BusinessException(SharedErrorCodes.BranchRecoveryNotRequired)
                    .WithData("OrganizationUnitId", OrganizationUnitId);
            }

            RecoveryRequiredAt = null;
            RecoveryReason = null;
        }
    }

    public static class BranchOperationStateConsts
    {
        /// <summary>Kurtarma gerekçesi; serbest metin ama sır taşımaz.</summary>
        public const int MaxRecoveryReasonLength = 512;
    }
}
