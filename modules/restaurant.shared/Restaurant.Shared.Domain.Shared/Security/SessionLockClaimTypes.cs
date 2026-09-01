namespace Restaurant.Shared.Security
{
    /// <summary>
    /// Oturum kilidi için dinamik claim.
    /// Her istekte yeniden hesaplanır; token'a kalıcı gömülmez.
    /// </summary>
    public static class SessionLockClaimTypes
    {
        public const string SessionLocked = "session_locked";

        public const string TrueValue = "true";
    }
}
