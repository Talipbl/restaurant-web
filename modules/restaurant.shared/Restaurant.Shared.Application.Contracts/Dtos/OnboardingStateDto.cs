using Restaurant.Shared.Enums;

namespace Restaurant.Shared.Dtos
{
    /// <summary>
    /// bkz. REST-270 - wizard'ın ihtiyaç duyduğu her şey tek çağrıda.
    ///
    /// Ön-dolu değerler (görünen ad, admin e-postası) buradan gelir: kiracı oluşturulurken zaten
    /// verilmiş bir bilgiyi kullanıcıya ikinci kez sormak, wizard'ı gereksiz uzatır.
    /// </summary>
    public class OnboardingStateDto
    {
        public OnboardingStatus Status { get; set; }

        public OnboardingStep CurrentStep { get; set; }

        /// <summary>Ön-dolu: kiracı oluşturulurken girilen görünen ad.</summary>
        public string? TenantDisplayName { get; set; }

        /// <summary>Ön-dolu: daveti alan admin kullanıcının e-postası.</summary>
        public string? AdminEmail { get; set; }

        /// <summary>O ana kadar girilmiş profil bilgileri; wizard alanları bununla doldurulur.</summary>
        public TenantProfileDto Profile { get; set; } = new();

        /// <summary>Yürürlükteki sözleşme sürümü onaylanmış mı.</summary>
        public bool IsTermsAccepted { get; set; }

        public bool IsPinSet { get; set; }

        /// <summary>Wizard'ın bitirilebilmesi için eksik kalan bir şey var mı.</summary>
        public bool CanComplete { get; set; }
    }
}
