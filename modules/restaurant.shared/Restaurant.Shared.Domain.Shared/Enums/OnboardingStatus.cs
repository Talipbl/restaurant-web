namespace Restaurant.Shared.Enums
{
    /// <summary>
    /// Kiracının ilk kurulum durumunu belirtir.
    /// Ayar olarak tutulur.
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
