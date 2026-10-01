namespace Restaurant.Shared.Enums
{
    /// <summary>Oturum kilidi denetim kaydı olay türleri.</summary>
    public enum SessionLockEventType
    {
        Locked = 1,
        Unlocked = 2,
        FailedPinAttempt = 3
    }
}
