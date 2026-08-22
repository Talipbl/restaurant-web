using Restaurant.Shared.Enums;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// Bir şubenin (OrganizationUnit) stok etkili işlemlere kapalı olup olmadığını tutan,
    /// modüller arası paylaşılan tek doğruluk kaynağı (bkz. REST-207). Bilinçli olarak
    /// <see cref="Restaurant.Shared.Organizations.IMultiOrganizationUnit"/> implemente ETMEZ -
    /// bu tip'i gören her okuma OrganizationUnitFilteredDbContext tarafından otomatik olarak
    /// "sadece mevcut/erişilebilir şube" ile filtrelenir, ama guard rastgele bir ouId için sorgu
    /// yapabilmeli ve "hangi şubeler donmuş" sorgusu TÜM şubeleri görebilmelidir.
    ///
    /// Kimliklendirici ilişki deseni: Id, ilgili OrganizationUnit'in Guid'i ile AYNIDIR (ayrı bir
    /// PK/FK çifti yok) - şube başına en fazla bir satır olabilir.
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

        public void Unfreeze()
        {
            IsStockFrozen = false;
            FrozenReason = null;
            FrozenReferenceId = null;
            FrozenAt = null;
            FrozenByUserId = null;
        }
    }
}
