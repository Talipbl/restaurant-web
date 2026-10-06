using System;

namespace Restaurant.Sync.Outbox;

public class SyncCommandOptions
{
    public const string SectionName = "BranchBox:CommandSync";

    /// <summary>Kutunun komutlarını buluta göndermesi; varsayılan kapalıdır, yapılandırmayla açılır.</summary>
    public bool Enabled { get; set; }

    public Guid? TenantId { get; set; }

    public Guid OrganizationUnitId { get; set; }

    public string? CloudBaseUrl { get; set; }

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan BaseRetryDelay { get; set; } = TimeSpan.FromSeconds(15);

    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Kuyruğu bloklayan dead-letter komutunun kendiliğinden yeniden denenme aralığı. Kalıcı ret çoğu
    /// zaman sonradan giderilen bir durumdan gelir (ör. bulutta kapanmamış önceki gün); bulut aynı inbox
    /// satırında yeniden dener ve denemeleri <c>SyncException</c>'da sayar. Kuyruk bloklu kaldıkça
    /// dead-letter heartbeat'te görünmeye devam eder.
    /// </summary>
    public TimeSpan DeadLetterRetryInterval { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromMinutes(2);

    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(60);

    public int MaxAttempts { get; set; } = 12;

    public int MaxCommandsPerRun { get; set; } = 100;

    public bool IsConfigured => Enabled && !string.IsNullOrWhiteSpace(CloudBaseUrl);
}
