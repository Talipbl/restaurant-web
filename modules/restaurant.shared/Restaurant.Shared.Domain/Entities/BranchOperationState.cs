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
    }
}
