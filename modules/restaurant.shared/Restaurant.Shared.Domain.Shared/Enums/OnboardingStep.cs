namespace Restaurant.Shared.Enums
{
    /// <summary>
    /// Kullanıcının onboarding'deki mevcut adımını belirtir.
    /// Veri doğrudan ilgili hedefe yazılır.
    /// </summary>
    public enum OnboardingStep
    {
        Password = 1,
        Contact = 2,
        Business = 3,
        Terms = 4,
        Pin = 5,
        Branch = 6,
        Summary = 7
    }
}
