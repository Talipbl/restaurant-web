using System;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Başlangıç aktarımında yazılan bir parti.
/// </summary>
/// <param name="PartitionIndex">
/// Bölüm başından sayılan sıra (0'dan). Kesintiden sonra atlanan kökler de sayılır; parti boyutu koşular
/// arasında değiştiyse sıra yaklaşıktır.
/// </param>
/// <param name="RootCount">Partideki kök kayıt sayısı.</param>
/// <param name="RecordCount">Partideki kayıt sayısı (kökler + bağlı satırlar; owned çocuklar sayılmaz).</param>
/// <param name="SectionAppliedRecordCount">Bu parti dâhil bölümde kalıcı olmuş kayıt toplamı.</param>
/// <param name="Elapsed">
/// Partinin kök grupları okunduktan sonra yazım ve kontrol noktasıyla commit'e kadar geçen süre; akıştan okuma
/// ve ayrıştırma dâhil değildir. Yazım bildiriminde o ana kadarki süredir.
/// </param>
public sealed record BootstrapPartitionInfo(
    Guid RunId,
    string SectionName,
    int PartitionIndex,
    int RootCount,
    long RecordCount,
    long SectionAppliedRecordCount,
    TimeSpan Elapsed);
