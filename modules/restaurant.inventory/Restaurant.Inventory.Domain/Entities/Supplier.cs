using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Inventory.Entities
{
    public class Supplier : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        /// <summary>
        /// Tedarikçi firma adı / ünvanı
        /// </summary>
        public string Title { get; private set; }

        /// <summary>
        /// Vergi No / TC Kimlik No
        /// </summary>
        public string IdentityNumber { get; private set; }

        /// <summary>
        /// Tedarikçi kodu
        /// Örn: SUP-001
        /// </summary>
        public string Code { get; private set; }

        /// <summary>
        /// Açıklama / not
        /// </summary>
        public string? Description { get; private set; }

        /// <summary>
        /// Aktif/Pasif durumu
        /// </summary>
        public bool IsActive { get; private set; }

        // Multi Tenant
        public Guid? TenantId { get; set; }

        // Navigation Property
        public virtual ICollection<Ingredient> Ingredients { get; private set; }

        protected Supplier()
        {
            Ingredients = new List<Ingredient>();
        }

        public Supplier(
            Guid id,
            string title,
            string identityNumber,
            string code
        ) : base(id)
        {
            SetTitle(title);
            SetIdentityNumber(identityNumber);
            SetCode(code);

            IsActive = true;

            Ingredients = new List<Ingredient>();
        }

        public void SetTitle(string title)
        {
            Title = Check.NotNullOrWhiteSpace(
                title,
                nameof(title),
                SupplierConsts.MaxTitleLength
            );
        }

        public void SetIdentityNumber(string identityNumber)
        {
            IdentityNumber = Check.NotNullOrWhiteSpace(
                identityNumber,
                nameof(identityNumber),
                SupplierConsts.IdentityNumberLength
            );

            // Basit doğrulama
            if (identityNumber.Length != 10 && identityNumber.Length != 11)
            {
                throw new ArgumentException(
                    "VKN must be 10 digits or TCKN must be 11 digits"
                );
            }

            if (!identityNumber.All(char.IsDigit))
            {
                throw new ArgumentException(
                    "VKN/TCKN must contain only numeric characters"
                );
            }

            IdentityNumber = identityNumber;
        }

        public void SetCode(string code)
        {
            Code = Check.NotNullOrWhiteSpace(
                code,
                nameof(code),
                SupplierConsts.MaxCodeLength
            );
        }

        public void SetDescription(string? description)
        {
            Description = description;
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
