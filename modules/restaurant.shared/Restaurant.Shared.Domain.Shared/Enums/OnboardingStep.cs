namespace Restaurant.Shared.Enums
{
    /// <summary>
    /// bkz. REST-267 - wizard'ın hangi adımında kalındığı. Yalnızca "nerede kalındı" bilgisidir;
    /// adım verisi doğrudan hedefine (Identity, TenantProfile, ayar, UserPin, OU) yazıldığı için
    /// bu değer kaybolsa da girilen veri geçerli kalır.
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
