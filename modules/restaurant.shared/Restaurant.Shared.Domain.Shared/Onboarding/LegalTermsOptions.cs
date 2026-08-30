namespace Restaurant.Shared.Onboarding;

/// <summary>
/// bkz. REST-273 - yürürlükteki kullanım şartları / KVKK aydınlatma metninin sürümü ve konumu.
/// <c>App:Legal</c> bölümünden bağlanır.
///
/// Sürüm bir TARİH gibi yazılır (ör. <c>2026-08-01</c>) ve metin her değiştiğinde ilerletilir.
/// Kiracının kabul ettiği sürüm profilinde saklandığı için, sürüm ilerlediğinde kimlerin hangi
/// metni onayladığı geriye dönük olarak bilinir.
/// </summary>
public class LegalTermsOptions
{
    public const string SectionName = "App:Legal";

    /// <summary>Yürürlükteki sürüm.</summary>
    public string TermsVersion { get; set; } = DefaultTermsVersion;

    /// <summary>
    /// Metin dosyalarının sunulduğu kök yol. Dosya adı deseni:
    /// <c>{BaseUrl}/{version}/terms.{culture}.html</c> ve <c>{BaseUrl}/{version}/privacy.{culture}.html</c>.
    /// </summary>
    public string BaseUrl { get; set; } = DefaultBaseUrl;

    /// <summary>Metnin bulunmadığı bir dil istendiğinde bu dile düşülür.</summary>
    public string FallbackCulture { get; set; } = DefaultFallbackCulture;

    public const string DefaultTermsVersion = "2026-08-01";
    public const string DefaultBaseUrl = "/legal";
    public const string DefaultFallbackCulture = "tr";

    /// <summary>Metinlerin sunulduğu diller. Bu listede olmayan bir kültür için FallbackCulture kullanılır.</summary>
    public static readonly string[] SupportedCultures = ["tr", "en", "ru"];
}
