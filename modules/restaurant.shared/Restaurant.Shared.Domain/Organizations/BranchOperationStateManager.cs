using Restaurant.Shared.Authority;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Sync;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// <see cref="BranchOperationState"/>'in tek yazma/okuma yolu. Dondurma/çözme yalnızca sayım
    /// akışından çağrılmalıdır; bu sınıf bilinçli olarak bir AppService/Controller'a bağlanmaz -
    /// genel bir "şubeyi dondur" ucu YOKTUR.
    /// </summary>
    public class BranchOperationStateManager : DomainService, IBranchOperationGuard
    {
        private readonly IRepository<BranchOperationState, Guid> _repository;
        private readonly IWriteAuthorityContext _writeAuthorityContext;

        public BranchOperationStateManager(
            IRepository<BranchOperationState, Guid> repository,
            IWriteAuthorityContext writeAuthorityContext)
        {
            _repository = repository;
            _writeAuthorityContext = writeAuthorityContext;
        }

        public virtual async Task<bool> IsStockFrozenAsync(Guid organizationUnitId)
        {
            var state = await _repository.FindAsync(organizationUnitId);
            return state?.IsStockFrozen ?? false;
        }

        public virtual async Task EnsureBranchWritesAllowedAsync(Guid organizationUnitId)
        {
            var state = await _repository.FindAsync(organizationUnitId);

            EnsureCloudWriteAllowed(state);
        }

        public virtual async Task EnsureStockOperationsAllowedAsync(Guid organizationUnitId)
        {
            var state = await _repository.FindAsync(organizationUnitId);

            // Cutover ŞUBEYE AİT HER yazmayı kapatır; stok işlemi de buna dâhildir. Kontrolü
            // stok dondurmadan önce yapıyoruz ki "neden yazamıyorum" sorusunun cevabı en kapsayıcı
            // sebebi göstersin.
            EnsureCloudWriteAllowed(state);

            if (state is { IsStockFrozen: true })
            {
                // "net hata kodu: hangi şube, hangi sayım, kim ne zaman başlattı"
                throw new BusinessException(SharedErrorCodes.BranchStockFrozen)
                    .WithData("OrganizationUnitId", organizationUnitId)
                    .WithData("FrozenReferenceId", state.FrozenReferenceId)
                    .WithData("FrozenAt", state.FrozenAt)
                    .WithData("FrozenByUserId", state.FrozenByUserId);
            }
        }

        public virtual async Task FreezeAsync(
            Guid organizationUnitId,
            BranchFreezeReason reason,
            Guid? referenceId,
            Guid frozenByUserId)
        {
            var state = await _repository.FindAsync(organizationUnitId);

            if (state == null)
            {
                state = new BranchOperationState(organizationUnitId);
                state.Freeze(reason, referenceId, frozenByUserId, Clock.Now);

                await _repository.InsertAsync(state, autoSave: true);
                return;
            }

            state.Freeze(reason, referenceId, frozenByUserId, Clock.Now);
            await _repository.UpdateAsync(state, autoSave: true);
        }

        /// <summary>
        /// Dondurmayı yalnızca onu koyan akış çözebilir - sebep/referans eşleşmezse
        /// <see cref="SharedErrorCodes.BranchFreezeOwnerMismatch"/> fırlatılır.
        /// </summary>
        public virtual async Task UnfreezeAsync(
            Guid organizationUnitId,
            BranchFreezeReason expectedReason,
            Guid? expectedReferenceId)
        {
            var state = await _repository.GetAsync(organizationUnitId);
            state.Unfreeze(expectedReason, expectedReferenceId);

            await _repository.UpdateAsync(state, autoSave: true);
        }

        /// <summary>
        /// "Hangi şubeler şu an donmuş" - tek sorgu. Şube filtresi uygulanmadığından kiracının TÜM
        /// donmuş şubelerini döner; sonucu doğrudan dışa verme, çağıranın erişebildiği şube kümesine
        /// kırp (bkz. StockVisibilityGuard).
        /// </summary>
        public virtual async Task<List<BranchOperationState>> GetFrozenBranchesAsync()
        {
            return await _repository.GetListAsync(x => x.IsStockFrozen);
        }

        /* ========================================
         * KUTU GEÇİŞ KİLİDİ (bkz. REST-319)
         * ======================================== */

        /// <summary>
        /// Geçiş kilidini koyar; satır yoksa oluşturur. Aynı kutu için idempotenttir — paket
        /// üretimi yeniden denenebilir bir işlemdir.
        /// </summary>
        public virtual async Task LockForCutoverAsync(
            Guid organizationUnitId,
            Guid branchBoxId,
            Guid lockedByUserId)
        {
            var state = await _repository.FindAsync(organizationUnitId);

            if (state == null)
            {
                state = new BranchOperationState(organizationUnitId);
                state.LockForCutover(branchBoxId, lockedByUserId, Clock.Now);

                await _repository.InsertAsync(state, autoSave: true);
                return;
            }

            state.LockForCutover(branchBoxId, lockedByUserId, Clock.Now);
            await _repository.UpdateAsync(state, autoSave: true);
        }

        /// <summary>Geçiş kilidini kaldırır; kilidi koyan kutu dışında kimse çözemez.</summary>
        public virtual async Task ReleaseCutoverLockAsync(Guid organizationUnitId, Guid branchBoxId)
        {
            var state = await _repository.FindAsync(organizationUnitId);

            if (state == null)
            {
                return;
            }

            state.ReleaseCutoverLock(branchBoxId);
            await _repository.UpdateAsync(state, autoSave: true);
        }

        public virtual async Task<bool> IsCutoverLockedAsync(Guid organizationUnitId)
        {
            var state = await _repository.FindAsync(organizationUnitId);
            return state?.IsCutoverLocked ?? false;
        }

        /* ========================================
         * ŞUBENİN SAHİBİ ve KURTARMA (bkz. REST-321)
         * ======================================== */

        /// <summary>
        /// Yazma otoritesini kutuya devreder; satır yoksa oluşturur. <b>Aktivasyonla aynı iş
        /// biriminde</b> çağrılmalıdır (bkz. <c>BranchBoxManager.ActivateAsync</c>).
        /// </summary>
        public virtual async Task AssignBranchAuthorityAsync(Guid organizationUnitId, Guid branchBoxId)
        {
            var state = await _repository.FindAsync(organizationUnitId);

            if (state == null)
            {
                state = new BranchOperationState(organizationUnitId);
                state.AssignBranchAuthority(branchBoxId, Clock.Now);

                await _repository.InsertAsync(state, autoSave: true);
                return;
            }

            state.AssignBranchAuthority(branchBoxId, Clock.Now);
            await _repository.UpdateAsync(state, autoSave: true);
        }

        /// <summary>
        /// Acil iptal sonrası şubeyi kurtarma bekler hâle getirir. Bulut yazması AÇILMAZ —
        /// kutu bir süre daha satmaya devam ediyor olabilir.
        /// </summary>
        public virtual async Task RequireRecoveryAsync(Guid organizationUnitId, string reason)
        {
            var state = await _repository.FindAsync(organizationUnitId);

            if (state == null)
            {
                state = new BranchOperationState(organizationUnitId);
                state.RequireRecovery(reason, Clock.Now);

                await _repository.InsertAsync(state, autoSave: true);
                return;
            }

            state.RequireRecovery(reason, Clock.Now);
            await _repository.UpdateAsync(state, autoSave: true);
        }

        /// <summary>Kurtarmayı tamamlar; bulut yazması ancak burada açılır.</summary>
        public virtual async Task CompleteRecoveryAsync(Guid organizationUnitId)
        {
            var state = await _repository.FindAsync(organizationUnitId)
                ?? throw new BusinessException(SharedErrorCodes.BranchRecoveryNotRequired)
                    .WithData("OrganizationUnitId", organizationUnitId);

            state.CompleteRecovery();
            await _repository.UpdateAsync(state, autoSave: true);
        }

        public virtual async Task<BranchOperationState?> FindAsync(Guid organizationUnitId)
        {
            return await _repository.FindAsync(organizationUnitId);
        }

        /// <summary>
        /// bkz. REST-321 - şubeye <b>bulut adına</b> yazılabilir mi.
        ///
        /// <para>
        /// Kural bilinçli olarak <b>yazma otoritesine</b> bağlıdır, "çağrı bulut host'unda mı"
        /// sorusuna değil. Sebebi kabul kriteri 4: replay bulutta koşar ama
        /// <see cref="WriteAuthorityKind.Branch"/> bağlamındadır; host'a bakan bir kural kutunun
        /// gönderdiği satışları da reddeder ve çevrimdışı satış buluta hiç giremezdi.
        /// </para>
        ///
        /// <para>
        /// Aynı seçim, <see cref="BranchOperationState"/>'in başlangıç paketiyle KOPYALANMASINDAN
        /// doğan tuzağı da kapatıyor: paket kilit konduktan SONRA üretildiği için kutuya giden
        /// kopya <c>CutoverLockedAt</c> dolu gelir ve kutuda kilidi kaldıran hiçbir akış yoktur.
        /// Kilidi her otorite için uygulasaydık aktive edilen kutu kendi veritabanında satış
        /// yapamazdı. Kilit ve sahiplik <b>bulut tarafının</b> kurallarıdır.
        /// </para>
        /// </summary>
        private void EnsureCloudWriteAllowed(BranchOperationState? state)
        {
            if (state == null)
            {
                return;
            }

            // Şube adına yürüyen yazma (kutunun kendi yazımı ya da bulutta replay) kapsam dışı.
            if (_writeAuthorityContext.Current.Kind != WriteAuthorityKind.Cloud)
            {
                return;
            }

            // Başlangıç paketinin uygulanması komut değil, hazır satırların yazımıdır; taşıyacak
            // bir otoritesi yoktur (bkz. BootstrapImportScope).
            if (BootstrapImportScope.IsImporting)
            {
                return;
            }

            EnsureNotCutoverLocked(state);

            if (state.IsRecoveryRequired)
            {
                throw new BusinessException(SharedErrorCodes.BranchRecoveryRequired)
                    .WithData("OrganizationUnitId", state.OrganizationUnitId)
                    .WithData("RecoveryRequiredAt", state.RecoveryRequiredAt);
            }

            if (state.IsAuthorityHeldByBox)
            {
                throw new BusinessException(SharedErrorCodes.BranchAuthorityHeldByBox)
                    .WithData("OrganizationUnitId", state.OrganizationUnitId)
                    .WithData("ActiveBranchBoxId", state.ActiveBranchBoxId)
                    .WithData("BranchAuthorityActivatedAt", state.BranchAuthorityActivatedAt);
            }
        }

        private static void EnsureNotCutoverLocked(BranchOperationState state)
        {
            if (!state.IsCutoverLocked)
            {
                return;
            }

            throw new BusinessException(SharedErrorCodes.BranchCutoverLocked)
                .WithData("OrganizationUnitId", state.OrganizationUnitId)
                .WithData("CutoverBranchBoxId", state.CutoverBranchBoxId)
                .WithData("CutoverLockedAt", state.CutoverLockedAt);
        }
    }
}
