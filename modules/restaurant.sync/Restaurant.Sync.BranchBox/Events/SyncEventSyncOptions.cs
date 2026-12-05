using System;

namespace Restaurant.Sync.Events;

/// <summary>
/// Kutunun olay gönderimi. Açma kapama ayarı yoktur: yukarı kanalda yeni yola geçmiş tipler yalnız
/// olayla gider, hat kapanırsa bu tiplerin verisi buluta hiç ulaşmaz. Bulut adresini ve kimliği
/// komut yolundan alır.
/// </summary>
public class SyncEventSyncOptions
{
    public const string SectionName = "BranchBox:EventSync";

    /// <summary>Geçici retten sonraki ilk bekleme; her denemede ikiye katlanır.</summary>
    public TimeSpan BaseRetryDelay { get; set; } = TimeSpan.FromSeconds(15);

    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Bir turda en çok kaç akışın başındaki olay gönderilir.</summary>
    public int MaxEventsPerRun { get; set; } = 100;
}
