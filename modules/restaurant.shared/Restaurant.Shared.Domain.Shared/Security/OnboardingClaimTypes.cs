namespace Restaurant.Shared.Security
{
    /// <summary>
    /// bkz. REST-269 - ilk kurulumu tamamlanmamış bir oturumu işaretleyen claim.
    ///
    /// SessionLockClaimTypes İLE AYNI gerekçe: bu claim cookie/token'a KALICI olarak gömülmez,
    /// her istekte sunucu tarafında yeniden hesaplanır (bkz. OnboardingDynamicClaimsContributor).
    /// Böylece hem çerezli hem Bearer token'lı isteklerde aynı şekilde geçerlidir ve wizard
    /// tamamlandığı anda - yeni bir token beklenmeden - düşer.
    /// </summary>
    public static class OnboardingClaimTypes
    {
        public const string OnboardingPending = "onboarding_pending";

        public const string TrueValue = "true";
    }
}
