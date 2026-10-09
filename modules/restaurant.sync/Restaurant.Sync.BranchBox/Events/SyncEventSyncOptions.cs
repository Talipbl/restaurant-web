using System;

namespace Restaurant.Sync.Events;

/// <summary>
/// Kutunun olay hattı: olay yakalama ve gönderim. Varsayılan kapalıdır. Kutu başına (yani şube
/// başına) yapılandırılır; açıkken komut yolu da çalıştığı için bulutta aynı tablolara iki yol
/// yazar, bu yüzden hat yalnız gölge modla birlikte açılır.
/// </summary>
public class SyncEventSyncOptions
{
    public const string SectionName = "BranchBox:EventSync";

    public bool Enabled { get; set; }

    /// <summary>Geçici retten sonraki ilk bekleme; her denemede ikiye katlanır.</summary>
    public TimeSpan BaseRetryDelay { get; set; } = TimeSpan.FromSeconds(15);

    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Bir turda en çok kaç akışın başındaki olay gönderilir.</summary>
    public int MaxEventsPerRun { get; set; } = 100;
}
