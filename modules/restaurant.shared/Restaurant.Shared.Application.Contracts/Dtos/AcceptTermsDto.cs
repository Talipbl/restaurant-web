namespace Restaurant.Shared.Dtos
{
    /// <summary>bkz. REST-273 - sözleşme/KVKK onayı.</summary>
    public class AcceptTermsDto
    {
        /// <summary>
        /// Onaylanan metnin sürümü. Yürürlükteki sürümle uyuşmuyorsa istek reddedilir -
        /// kullanıcı eski bir sayfayı açık bırakmış olabilir ve görmediği bir metni onaylamış
        /// sayılmamalıdır.
        /// </summary>
        public string Version { get; set; } = string.Empty;

        /// <summary>Pazarlama iletişimi izni. Ayrı ve isteğe bağlıdır; varsayılanı kapalıdır.</summary>
        public bool MarketingConsent { get; set; }
    }
}
