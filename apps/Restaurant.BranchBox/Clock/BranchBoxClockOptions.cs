namespace Restaurant.BranchBox.Clock;

public sealed class BranchBoxClockOptions
{
    public const string SectionName = "BranchBox:Clock";

    /// <summary>Güvenli dağıtım için yeni zaman otoritesi varsayılan kapalıdır.</summary>
    public bool Enabled { get; set; }

    public TimeSpan DriftWarningThreshold { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan SynchronizationStaleThreshold { get; set; } = TimeSpan.FromHours(6);

    public TimeSpan BackwardJumpTolerance { get; set; } = TimeSpan.FromSeconds(2);

    public TimeSpan TerminalSkewWarningThreshold { get; set; } = TimeSpan.FromMinutes(2);

    public void Validate()
    {
        if (DriftWarningThreshold <= TimeSpan.Zero || SynchronizationStaleThreshold <= TimeSpan.Zero ||
            BackwardJumpTolerance < TimeSpan.Zero || TerminalSkewWarningThreshold <= TimeSpan.Zero)
        {
            throw new InvalidOperationException($"{SectionName} süre ayarları geçersiz.");
        }
    }
}
