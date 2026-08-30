namespace Restaurant.Shared.Enums
{
    /// <summary>
    /// bkz. REST-267 - kiracının ilk kurulum akışının nerede olduğu. Ayar olarak tutulur
    /// (<c>Shared.Onboarding.Status</c>), ayrı bir tablo yoktur.
    /// </summary>
    public enum OnboardingStatus
    {
        /// <summary>Davet linki üretildi ama henüz kullanılmadı.</summary>
        NotStarted = 1,

        /// <summary>Davet linki tüketildi, wizard devam ediyor.</summary>
        InProgress = 2,

        /// <summary>Wizard tamamlandı; kiracı normal kullanıma açık.</summary>
        Completed = 3
    }
}
