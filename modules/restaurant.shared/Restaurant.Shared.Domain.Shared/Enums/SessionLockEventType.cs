namespace Restaurant.Shared.Enums
{
    /// <summary>bkz. REST-234 - oturum kilidi denetim kaydı olay türü.</summary>
    public enum SessionLockEventType
    {
        Locked = 1,
        Unlocked = 2,
        FailedPinAttempt = 3
    }
}
