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
        /// Vergi Dairesi
        /// </summary>
        public string? TaxOffice { get; private set; }

        /// <summary>
        /// Yetkili kişi / iletişim kişisi
        /// </summary>
        public string? ContactPerson { get; private set; }

        /// <summary>
        /// Telefon
        /// </summary>
        public string? PhoneNumber { get; private set; }

        /// <summary>
        /// E-posta
        /// </summary>
        public string? Email { get; private set; }

        /// <summary>
        /// Adres
        /// </summary>
        public string? Address { get; private set; }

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
            Description = Check.Length(description, nameof(description), SupplierConsts.MaxDescriptionLength);
        }

        public void SetTaxOffice(string? taxOffice)
        {
            TaxOffice = Check.Length(taxOffice, nameof(taxOffice), SupplierConsts.MaxTaxOfficeLength);
        }

        public void SetContactPerson(string? contactPerson)
        {
            ContactPerson = Check.Length(contactPerson, nameof(contactPerson), SupplierConsts.MaxContactPersonLength);
        }

        public void SetPhoneNumber(string? phoneNumber)
        {
            PhoneNumber = Check.Length(phoneNumber, nameof(phoneNumber), SupplierConsts.MaxPhoneNumberLength);
        }

        public void SetEmail(string? email)
        {
            Email = Check.Length(email, nameof(email), SupplierConsts.MaxEmailLength);
        }

        public void SetAddress(string? address)
        {
            Address = Check.Length(address, nameof(address), SupplierConsts.MaxAddressLength);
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
