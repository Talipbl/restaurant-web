using System;
using System.Linq.Expressions;
using Restaurant.Shared.Enums;

namespace Restaurant.Shared.Onboarding;

/// <summary>
/// TenantProfile entity'sindeki <see cref="TenantProfile.CompletionPercentage"/> özelliğinin 
/// SQL'e çevrilebilir ifade karşılığı.
/// </summary>
public static class TenantProfileCompleteness
{
    public static readonly Expression<Func<TenantProfile, bool>> Contact =
        p => p.ContactFullName != null &&
             p.ContactEmail != null &&
             p.ContactPhone != null;

    public static readonly Expression<Func<TenantProfile, bool>> Company =
        p => p.LegalName != null &&
             p.LegalEntityType != null &&
             p.TaxOffice != null &&
             p.TaxNumber != null;

    public static readonly Expression<Func<TenantProfile, bool>> BusinessAddress =
        p => p.BusinessAddress.City != "" &&
             p.BusinessAddress.District != "" &&
             p.BusinessAddress.Line != "";

    public static readonly Expression<Func<TenantProfile, bool>> Business =
        p => p.BusinessType != null &&
             p.ServiceTypes != TenantServiceTypes.None;

    /// <summary>
    /// Fatura bölümü: fatura e-postası var VE geçerli bir fatura adresi var. Fatura adresi
    /// boşsa işletme adresi devreye girer - bu yüzden iki dallı.
    /// </summary>
    public static readonly Expression<Func<TenantProfile, bool>> Billing =
        p => p.BillingEmail != null &&
             ((p.BillingAddress.City != "" && p.BillingAddress.District != "" && p.BillingAddress.Line != "") ||
              (p.BillingAddress.Country == "" &&
               p.BillingAddress.City == "" &&
               p.BillingAddress.District == "" &&
               p.BillingAddress.Line == "" &&
               p.BillingAddress.PostalCode == "" &&
               p.BusinessAddress.City != "" && p.BusinessAddress.District != "" && p.BusinessAddress.Line != ""));

    /// <summary>Beş bölümün de tamam olduğu profiller (yani <c>CompletionPercentage == 100</c>).</summary>
    public static readonly Expression<Func<TenantProfile, bool>> Complete =
        p => (p.ContactFullName != null && p.ContactEmail != null && p.ContactPhone != null) &&
             (p.LegalName != null && p.LegalEntityType != null && p.TaxOffice != null && p.TaxNumber != null) &&
             (p.BusinessAddress.City != "" && p.BusinessAddress.District != "" && p.BusinessAddress.Line != "") &&
             (p.BusinessType != null && p.ServiceTypes != TenantServiceTypes.None) &&
             (p.BillingEmail != null &&
              ((p.BillingAddress.City != "" && p.BillingAddress.District != "" && p.BillingAddress.Line != "") ||
               (p.BillingAddress.Country == "" &&
                p.BillingAddress.City == "" &&
                p.BillingAddress.District == "" &&
                p.BillingAddress.Line == "" &&
                p.BillingAddress.PostalCode == "" &&
                p.BusinessAddress.City != "" && p.BusinessAddress.District != "" && p.BusinessAddress.Line != "")));
}
