using System;
using System.Net.Mail;
using Restaurant.Shared.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Onboarding;

/// <summary>
/// bkz. REST-271 - kiracı (işletme) hakkında topladığımız olgular: yetkili kişi, firma/legal
/// bilgileri, adres, fatura bilgileri ve iletişim kanalları.
///
/// NEDEN AYRI ENTITY: bu veri SORGULANABİLİR olmalı (host admin "vergi no'su eksik kiracılar"ı
/// listeleyebilmeli), bu yüzden ayar olarak tutulamaz. Tenant üzerinde extra property de olmaz:
/// AbpTenantManagement.Tenants.Update host-only olduğundan kiracı admini kendi bilgisini yazamazdı.
///
/// AYRIM KURALI: uygulamanın DAVRANIŞINI değiştiren şey (zaman dilimi, para birimi, işletme günü
/// kapanış saati) ayardır; kiracı hakkında bir OLGU olan şey buraya yazılır.
///
/// KVKK: yetkili kişi alanları kişisel veridir - loglara yazılmamalı, kiracı silindiğinde bu
/// kayıt da silinmelidir (bkz. TenantProfileManager.DeleteForTenantAsync).
///
/// Alanların çoğu nullable'dır: profil parça parça, farklı zamanlarda doldurulur ve "henüz
/// verilmedi" ile "boş verildi" ayrımı raporlama için anlamlıdır. Adresler ise (EF'in opsiyonel
/// owned type sınırı yüzünden) daima vardır; bkz. <see cref="Address"/>.
/// </summary>
public class TenantProfile : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public Guid? TenantId { get; private set; }

    /* ---------------- Yetkili kişi ---------------- */

    public string? ContactFullName { get; private set; }

    /// <summary>Görev/ünvan (ör. "İşletme Müdürü").</summary>
    public string? ContactTitle { get; private set; }

    public string? ContactEmail { get; private set; }

    /// <summary>E.164 biçiminde saklanır - bkz. <see cref="PhoneNumberNormalizer"/>.</summary>
    public string? ContactPhone { get; private set; }

    public DateTime? ContactEmailVerifiedAt { get; private set; }

    /* ---------------- Firma / legal ---------------- */

    /// <summary>Ticari ünvan. Markadan (Tenant.DisplayName) farklı olabilir.</summary>
    public string? LegalName { get; private set; }

    public LegalEntityType? LegalEntityType { get; private set; }

    public string? TaxOffice { get; private set; }

    /// <summary>Şahıs şirketinde TCKN, diğerlerinde VKN.</summary>
    public string? TaxNumber { get; private set; }

    public string? MersisNo { get; private set; }

    /* ---------------- Adresler ---------------- */

    public Address BusinessAddress { get; private set; } = Address.Empty;

    /// <summary>Boş ise fatura adresi olarak <see cref="BusinessAddress"/> kullanılır.</summary>
    public Address BillingAddress { get; private set; } = Address.Empty;

    /* ---------------- İşletme ---------------- */

    public BusinessType? BusinessType { get; private set; }

    public TenantServiceTypes ServiceTypes { get; private set; } = TenantServiceTypes.None;

    public int? SeatCapacity { get; private set; }

    public int? BranchCount { get; private set; }

    public EmployeeRange? EmployeeRange { get; private set; }

    /* ---------------- Fatura ---------------- */

    public string? BillingEmail { get; private set; }

    public bool IsEInvoiceTaxpayer { get; private set; }

    /* ---------------- Kanallar ---------------- */

    public string? Website { get; private set; }

    public string? InstagramHandle { get; private set; }

    /* ---------------- Sözleşme / KVKK onayı (REST-273) ---------------- */

    /// <summary>
    /// Kabul edilen metnin sürümü. Sürüm ilerlediğinde bu alan ESKİ sürümde kalır - böylece
    /// "kim hangi metni kabul etti" sorusu geriye dönük cevaplanabilir ve ileride yeniden onay
    /// isteme mekanizması kurulabilir.
    /// </summary>
    public string? TermsVersion { get; private set; }

    public DateTime? TermsAcceptedAt { get; private set; }

    /// <summary>
    /// Onayın verildiği istemci IP'si. Reverse proxy arkasında gerçek istemciyi görebilmek
    /// ForwardedHeaders yapılandırmasına bağlıdır (bkz. WebModule.ConfigureForwardedHeaders).
    /// </summary>
    public string? TermsAcceptedIp { get; private set; }

    public Guid? TermsAcceptedByUserId { get; private set; }

    /// <summary>
    /// Pazarlama iletişimi izni. Sözleşme onayından AYRIDIR ve varsayılan olarak KAPALIDIR:
    /// zorunlu tutulamaz, wizard'ı geçmeye engel olamaz.
    /// </summary>
    public bool MarketingConsent { get; private set; }

    /// <summary>EF için.</summary>
    protected TenantProfile()
    {
    }

    public TenantProfile(Guid id, Guid tenantId) : base(id)
    {
        TenantId = tenantId;
    }

    /// <summary>Fatura adresi ayrıca verilmemişse işletme adresi geçerlidir.</summary>
    public Address EffectiveBillingAddress => BillingAddress.IsEmpty ? BusinessAddress : BillingAddress;

    /// <summary>
    /// Profilin ne kadarının doldurulduğu. Beş bölüm eşit ağırlıklıdır (her biri %20):
    /// yetkili kişi, firma, işletme adresi, işletme bilgileri, fatura. Bölüm ya tamamdır ya
    /// değildir - yarım doldurulmuş bir bölüm kullanıcıya "neredeyse bitti" hissi vermemeli.
    /// </summary>
    public int CompletionPercentage
    {
        get
        {
            var completed = 0;

            if (IsContactComplete)
            {
                completed++;
            }

            if (IsCompanyComplete)
            {
                completed++;
            }

            if (BusinessAddress.IsComplete)
            {
                completed++;
            }

            if (IsBusinessComplete)
            {
                completed++;
            }

            if (IsBillingComplete)
            {
                completed++;
            }

            return completed * 20;
        }
    }

    public bool IsContactComplete =>
        !ContactFullName.IsNullOrWhiteSpace() &&
        !ContactEmail.IsNullOrWhiteSpace() &&
        !ContactPhone.IsNullOrWhiteSpace();

    public bool IsCompanyComplete =>
        !LegalName.IsNullOrWhiteSpace() &&
        LegalEntityType.HasValue &&
        !TaxOffice.IsNullOrWhiteSpace() &&
        !TaxNumber.IsNullOrWhiteSpace();

    public bool IsBusinessComplete =>
        BusinessType.HasValue &&
        ServiceTypes != TenantServiceTypes.None;

    public bool IsBillingComplete =>
        !BillingEmail.IsNullOrWhiteSpace() &&
        EffectiveBillingAddress.IsComplete;

    public void SetContact(string? fullName, string? title, string? email, string? phone)
    {
        ContactFullName = TrimToNull(fullName);
        ContactTitle = TrimToNull(title);
        ContactEmail = NormalizeEmail(email, SharedErrorCodes.TenantProfileInvalidContactEmail);
        ContactPhone = NormalizePhone(phone);
    }

    public void MarkContactEmailVerified(DateTime verifiedAt)
    {
        if (ContactEmail.IsNullOrWhiteSpace())
        {
            throw new BusinessException(SharedErrorCodes.TenantProfileContactEmailMissing);
        }

        ContactEmailVerifiedAt = verifiedAt;
    }

    public void SetCompany(
        string? legalName,
        LegalEntityType? legalEntityType,
        string? taxOffice,
        string? taxNumber,
        string? mersisNo)
    {
        var normalizedTaxNumber = TrimToNull(taxNumber);

        // Vergi kimliği ancak tüzel kişilik tipiyle birlikte anlamlıdır: hangi algoritmayla
        // doğrulanacağını o belirler.
        if (normalizedTaxNumber != null)
        {
            if (!legalEntityType.HasValue)
            {
                throw new BusinessException(SharedErrorCodes.TenantProfileLegalEntityTypeRequired);
            }

            if (!TurkishTaxIdentifierValidator.IsValidFor(legalEntityType.Value, normalizedTaxNumber))
            {
                throw new BusinessException(SharedErrorCodes.TenantProfileInvalidTaxNumber);
            }
        }

        LegalName = TrimToNull(legalName);
        LegalEntityType = legalEntityType;
        TaxOffice = TrimToNull(taxOffice);
        TaxNumber = normalizedTaxNumber;
        MersisNo = TrimToNull(mersisNo);
    }

    public void SetBusinessAddress(Address? address)
    {
        BusinessAddress = address ?? Address.Empty;
    }

    public void SetBusiness(
        BusinessType? businessType,
        TenantServiceTypes serviceTypes,
        int? seatCapacity,
        int? branchCount,
        EmployeeRange? employeeRange)
    {
        if (seatCapacity is < 0)
        {
            throw new BusinessException(SharedErrorCodes.TenantProfileInvalidSeatCapacity);
        }

        if (branchCount is < 0)
        {
            throw new BusinessException(SharedErrorCodes.TenantProfileInvalidBranchCount);
        }

        BusinessType = businessType;
        ServiceTypes = serviceTypes;
        SeatCapacity = seatCapacity;
        BranchCount = branchCount;
        EmployeeRange = employeeRange;
    }

    public void SetBilling(string? billingEmail, Address? billingAddress, bool isEInvoiceTaxpayer)
    {
        BillingEmail = NormalizeEmail(billingEmail, SharedErrorCodes.TenantProfileInvalidBillingEmail);
        BillingAddress = billingAddress ?? Address.Empty;
        IsEInvoiceTaxpayer = isEInvoiceTaxpayer;
    }

    public void SetChannels(string? website, string? instagramHandle)
    {
        Website = TrimToNull(website);

        // Kullanıcılar '@' ile de yazıyor; tek biçimde saklansın.
        InstagramHandle = TrimToNull(instagramHandle)?.TrimStart('@');
    }

    /// <summary>
    /// bkz. REST-273 - sözleşme/KVKK onayını KANITLANABİLİR biçimde kaydeder: "kabul edildi"
    /// bayrağı hukuki olarak yetmez, hangi metnin hangi sürümünün ne zaman, kim tarafından ve
    /// hangi IP'den kabul edildiği tutulmalıdır.
    ///
    /// Sürümün GÜNCEL olup olmadığı burada denetlenmez - geçerli sürüm konfigürasyondan gelen bir
    /// uygulama bilgisidir (bkz. TenantProfileAppService.AcceptTermsAsync). Entity yalnızca
    /// kaydın eksiksiz olmasını garanti eder.
    /// </summary>
    public void AcceptTerms(string version, DateTime acceptedAt, string? ipAddress, Guid? userId, bool marketingConsent)
    {
        var normalizedVersion = TrimToNull(version);
        if (normalizedVersion == null)
        {
            throw new BusinessException(SharedErrorCodes.TenantProfileTermsVersionRequired);
        }

        TermsVersion = normalizedVersion;
        TermsAcceptedAt = acceptedAt;
        TermsAcceptedIp = TrimToNull(ipAddress);
        TermsAcceptedByUserId = userId;
        MarketingConsent = marketingConsent;
    }

    /// <summary>
    /// Pazarlama izni sözleşme onayından bağımsız olarak sonradan da değiştirilebilmelidir
    /// (kullanıcı iznini geri çekebilir).
    /// </summary>
    public void SetMarketingConsent(bool marketingConsent)
    {
        MarketingConsent = marketingConsent;
    }

    /// <summary>
    /// Verilen sürüm için geçerli bir onay var mı. REST-270'teki CompleteAsync bunu kullanır;
    /// sürüm ilerlediğinde eski onay bu sürüm için geçerli SAYILMAZ.
    /// </summary>
    public bool HasAcceptedTerms(string version)
    {
        return TermsVersion != null &&
               TermsAcceptedAt != null &&
               string.Equals(TermsVersion, version?.Trim(), StringComparison.Ordinal);
    }

    private static string? TrimToNull(string? value)
    {
        var trimmed = value?.Trim();
        return trimmed.IsNullOrEmpty() ? null : trimmed;
    }

    private static string? NormalizeEmail(string? value, string errorCode)
    {
        var trimmed = TrimToNull(value);
        if (trimmed == null)
        {
            return null;
        }

        if (!MailAddress.TryCreate(trimmed, out _))
        {
            throw new BusinessException(errorCode);
        }

        return trimmed;
    }

    private static string? NormalizePhone(string? value)
    {
        if (TrimToNull(value) == null)
        {
            return null;
        }

        if (!PhoneNumberNormalizer.TryNormalize(value, out var normalized))
        {
            throw new BusinessException(SharedErrorCodes.TenantProfileInvalidPhone);
        }

        return normalized;
    }
}
