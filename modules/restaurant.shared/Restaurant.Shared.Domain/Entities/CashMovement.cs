using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// bkz. REST-216 - satış dışı nakit giriş/çıkış hareketi (gider ödemesi, avans, çekme, takviye).
    /// StockTransaction (Inventory) ile AYNI desende: append-only log - hiçbir zaman
    /// güncellenmez/silinmez, bu yüzden CreationAuditedAggregateRoot yeterli (FullAudited gerekmez).
    /// Amount her zaman POZİTİF (magnitude) tutulur; yön Type'tan türetilir (bkz.
    /// CashMovementTypeExtensions.IsCashIn) - StockTransaction.Quantity'nin +/- işaret kuralının
    /// AKSİNE, burada iki ayrı alan (Type + pozitif Amount) tercih edildi çünkü Type zaten yönü
    /// benzersiz belirliyor ve raporlarda "ne kadar" ile "hangi sebepten" ayrı sorulabiliyor.
    /// </summary>
    public class CashMovement : CreationAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public const int MaxDescriptionLength = 500;

        public Guid? TenantId { get; private set; }

        public Guid OrganizationUnitId { get; set; }

        public Guid CashSessionId { get; private set; }

        public CashMovementType Type { get; private set; }

        /// <summary>Her zaman pozitif - yön Type'tan türetilir (bkz. sınıf üstü açıklama).</summary>
        public decimal Amount { get; private set; }

        public string Description { get; private set; }

        protected CashMovement()
        {
            Description = string.Empty;
        }

        public CashMovement(
            Guid id,
            Guid organizationUnitId,
            Guid cashSessionId,
            CashMovementType type,
            decimal amount,
            string description
        ) : base(id)
        {
            if (amount <= 0)
            {
                throw new BusinessException(SharedErrorCodes.CashMovementAmountMustBePositive)
                    .WithData("Amount", amount);
            }

            if (string.IsNullOrWhiteSpace(description))
            {
                throw new BusinessException(SharedErrorCodes.CashMovementDescriptionRequired);
            }

            OrganizationUnitId = organizationUnitId;
            CashSessionId = cashSessionId;
            Type = type;
            Amount = amount;
            Description = Check.Length(description, nameof(description), MaxDescriptionLength);
        }
    }
}
