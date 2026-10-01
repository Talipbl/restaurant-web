namespace Restaurant.BranchBox.Cloud.Rollout;

/// <summary>bkz. REST-331 Faz 2 - kutunun yazılım hedefini çekme ayarları.</summary>
public sealed class BranchBoxRolloutOptions
{
    public const string SectionName = "BranchBox:Rollout";

    /// <summary>Kanal açıkken hedefin yoklanma aralığı.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Kiracıda kanal kapalıyken (ya da hedef yokken) yoklama aralığı.</summary>
    public TimeSpan IdlePollInterval { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Paket indirmenin tek istekteki zaman aşımı; kesilen indirme kaldığı yerden sürer.</summary>
    public TimeSpan DownloadTimeout { get; set; } = TimeSpan.FromMinutes(30);

    public void Validate()
    {
        if (PollInterval <= TimeSpan.Zero || IdlePollInterval <= TimeSpan.Zero || DownloadTimeout <= TimeSpan.Zero)
        {
            throw new InvalidOperationException($"{SectionName} süre ayarları geçersiz.");
        }
    }
}
