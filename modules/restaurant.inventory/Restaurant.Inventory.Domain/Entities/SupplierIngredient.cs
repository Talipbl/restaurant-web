using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// Bir tedarikçinin bir <see cref="IngredientDefinition"/> için verdiği fiyat teklifi.
    /// Tenant geneli tutulur (fiyat anlaşması şube değil firma düzeyindedir) - <see cref="IngredientDefinition"/>
    /// ile aynı kapsamda.
    /// </summary>
    public class SupplierIngredient : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public Guid SupplierId { get; private set; }

        public Guid IngredientDefinitionId { get; private set; }

        /// <summary>
        /// Alış birimi başına fiyat, KDV HARİÇ. Doğrudan Ingredient.UnitCost'a akar - food cost'un
        /// girdisidir, bu yüzden net kalmak zorundadır. KDV oranı ayrı tutulur (bkz. TaxRate).
        /// </summary>
        public decimal UnitPrice { get; private set; }

        /// <summary>
        /// KDV oranı (%). Sipariş/fatura toplamının hesaplanması ve mutabakat için tutulur;
        /// food cost hesaplamasına dahil edilmez.
        /// </summary>
        public decimal TaxRate { get; private set; }

        public string Currency { get; private set; }

        /// <summary>
        /// Bu fiyatın geçerli olduğu alış birimi. IngredientDefinition.GetPurchaseUnits()
        /// sonucunda yer almak zorundadır (bkz. SupplierIngredientAppService).
        /// </summary>
        public string PurchaseUnitCode { get; private set; }

        public DateTime ValidFrom { get; private set; }

        /// <summary>
        /// null = açık uçlu (hâlâ geçerli).
        /// </summary>
        public DateTime? ValidTo { get; private set; }

        public decimal? MinimumOrderQuantity { get; private set; }

        public int? LeadTimeDays { get; private set; }

        public bool IsActive { get; private set; }

        public Guid? TenantId { get; set; }

        protected SupplierIngredient()
        {
        }

        public SupplierIngredient(
            Guid id,
            Guid supplierId,
            Guid ingredientDefinitionId,
            decimal unitPrice,
            decimal taxRate,
            string currency,
            string purchaseUnitCode,
            DateTime validFrom,
            DateTime? validTo = null
        ) : base(id)
        {
            SupplierId = supplierId;
            IngredientDefinitionId = ingredientDefinitionId;

            SetUnitPrice(unitPrice);
            SetTaxRate(taxRate);
            SetCurrency(currency);
            SetPurchaseUnitCode(purchaseUnitCode);
            SetValidityPeriod(validFrom, validTo);

            IsActive = true;
        }

        public void SetUnitPrice(decimal unitPrice)
        {
            if (unitPrice < 0)
            {
                throw new ArgumentException("Unit price cannot be negative", nameof(unitPrice));
            }

            UnitPrice = unitPrice;
        }

        public void SetTaxRate(decimal taxRate)
        {
            if (taxRate < 0 || taxRate > 100)
            {
                throw new ArgumentException("Tax rate must be between 0 and 100", nameof(taxRate));
            }

            TaxRate = taxRate;
        }

        public void SetCurrency(string currency)
        {
            Currency = Check.NotNullOrWhiteSpace(
                currency,
                nameof(currency),
                SupplierIngredientConsts.MaxCurrencyLength
            ).ToUpperInvariant();
        }

        public void SetPurchaseUnitCode(string purchaseUnitCode)
        {
            PurchaseUnitCode = Check.NotNullOrWhiteSpace(
                purchaseUnitCode,
                nameof(purchaseUnitCode),
                SupplierIngredientConsts.MaxPurchaseUnitCodeLength
            );
        }

        public void SetValidityPeriod(DateTime validFrom, DateTime? validTo)
        {
            if (validTo.HasValue && validTo.Value < validFrom)
            {
                throw new BusinessException(InventoryErrorCodes.SupplierIngredientValidToBeforeValidFrom)
                    .WithData("ValidFrom", validFrom)
                    .WithData("ValidTo", validTo.Value);
            }

            ValidFrom = validFrom;
            ValidTo = validTo;
        }

        /// <summary>
        /// Bu fiyatı belirtilen tarihte kapatır (yeni bir fiyat girişi eskisinin yerini aldığında
        /// çağrılır - bkz. SupplierIngredientAppService.CreateAsync).
        /// </summary>
        public void Close(DateTime validTo)
        {
            SetValidityPeriod(ValidFrom, validTo);
        }

        public void SetMinimumOrderQuantity(decimal? minimumOrderQuantity)
        {
            if (minimumOrderQuantity is < 0)
            {
                throw new ArgumentException("Minimum order quantity cannot be negative", nameof(minimumOrderQuantity));
            }

            MinimumOrderQuantity = minimumOrderQuantity;
        }

        public void SetLeadTime(int? leadTimeDays)
        {
            if (leadTimeDays < 0)
            {
                throw new ArgumentException("Lead time cannot be negative", nameof(leadTimeDays));
            }

            LeadTimeDays = leadTimeDays;
        }

        /// <summary>
        /// Verilen tarihte bu fiyatın geçerli olup olmadığı.
        /// </summary>
        public bool IsValidAt(DateTime date)
        {
            return ValidFrom <= date && (!ValidTo.HasValue || ValidTo.Value >= date);
        }

        /// <summary>
        /// Bu fiyatın geçerlilik aralığı, verilen aralıkla çakışıyor mu (her iki uç açık uçlu olabilir).
        /// </summary>
        public bool OverlapsWith(DateTime otherValidFrom, DateTime? otherValidTo)
        {
            var startsBeforeOtherEnds = !otherValidTo.HasValue || ValidFrom <= otherValidTo.Value;
            var endsAfterOtherStarts = !ValidTo.HasValue || ValidTo.Value >= otherValidFrom;

            return startsBeforeOtherEnds && endsAfterOtherStarts;
        }

        public void Activate()
        {
            IsActive = true;
        }

        public void Deactivate()
        {
            IsActive = false;
        }
    }
}
