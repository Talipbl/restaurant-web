namespace Restaurant.Shared.Security
{
    /// <summary>
    /// OnboardingClaimTypes, onboarding süreci tamamlanmamış bir oturumun işaretlenmesi için kullanılan claim türlerini tanımlar.
    /// Token'a kalıcı olarak eklenmez; her istekte dinamik olarak eklenir ve onboarding tamamlandığında kaldırılır.
    /// </summary>
    public static class OnboardingClaimTypes
    {
        public const string OnboardingPending = "onboarding_pending";

        public const string TrueValue = "true";
    }
}
