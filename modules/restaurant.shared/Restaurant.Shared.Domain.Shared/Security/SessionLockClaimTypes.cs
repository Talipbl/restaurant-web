namespace Restaurant.Shared.Security
{
    /// <summary>
    /// bkz. REST-231 - oturum kilidi ABP Dynamic Claims ile uygulanır: bu claim cookie/token'a
    /// KALICI olarak GÖMÜLMEZ, her istekte sunucu tarafında (o an kilitli mi) yeniden hesaplanır
    /// (bkz. Restaurant.Shared.Domain/Security/SessionLockDynamicClaimsContributor). Böylece hem
    /// çerez hem Bearer token ile gelen isteklerde aynı şekilde honor edilir - kilitlemeden önce
    /// verilmiş bir access token da bu kontrolden kaçamaz.
    /// </summary>
    public static class SessionLockClaimTypes
    {
        public const string SessionLocked = "session_locked";

        public const string TrueValue = "true";
    }
}
