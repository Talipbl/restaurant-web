namespace Restaurant.BranchBox.Cloud;

public sealed class BranchBoxCloudAgentOptions
{
    public const string SectionName = "BranchBox:CloudAgent";

    /// <summary>Yeni davranış güvenli dağıtım için varsayılan kapalıdır.</summary>
    public bool Enabled { get; set; }

    public string? CloudBaseUrl { get; set; }

    public string? IdentityDirectory { get; set; }

    public string EnrollmentTokenFileName { get; set; } = "enrollment-token.txt";

    public TimeSpan HeartbeatInterval { get; set; } = TimeSpan.FromMinutes(1);

    public TimeSpan BaseRetryDelay { get; set; } = TimeSpan.FromSeconds(15);

    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);

    public bool IsConfigured => Enabled && !string.IsNullOrWhiteSpace(CloudBaseUrl);

    public void Validate()
    {
        if (!Enabled)
        {
            return;
        }

        if (!Uri.TryCreate(CloudBaseUrl, UriKind.Absolute, out var cloudUri)
            || cloudUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException(
                $"{SectionName}:{nameof(CloudBaseUrl)} etkin bulut ajanı için mutlak bir HTTPS adresi olmalıdır.");
        }

        if (HeartbeatInterval <= TimeSpan.Zero
            || BaseRetryDelay <= TimeSpan.Zero
            || MaxRetryDelay < BaseRetryDelay
            || RequestTimeout <= TimeSpan.Zero)
        {
            throw new InvalidOperationException($"{SectionName} süre ayarları geçersiz.");
        }

        if (string.IsNullOrWhiteSpace(EnrollmentTokenFileName)
            || Path.GetFileName(EnrollmentTokenFileName) != EnrollmentTokenFileName)
        {
            throw new InvalidOperationException(
                $"{SectionName}:{nameof(EnrollmentTokenFileName)} yalnızca dosya adı içermelidir.");
        }
    }
}
