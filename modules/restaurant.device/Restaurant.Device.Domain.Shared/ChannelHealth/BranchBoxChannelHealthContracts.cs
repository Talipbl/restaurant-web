using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Devices.ChannelHealth
{
    /// <summary>
    /// Heartbeat'in kanal bazlı raporlarının SABİT kimlikleri.
    ///
    /// <para>
    /// Değerler kalıcıdır: hem tel üzerinde (kutu → bulut) hem veritabanında sayı olarak taşınır.
    /// Yeni kanal SONA eklenir; mevcut değer asla yeniden numaralanmaz. Bulutun tanımadığı bir
    /// değer (daha yeni sürüm kutu) reddedilmez, yok sayılır.
    /// </para>
    /// </summary>
    public enum BranchBoxChannel
    {
        Catalog = 1,
        Identity = 2,
        Configuration = 3,
        Definitions = 4,

        /// <summary>Kutudan buluta komut outbox'ı + buluttan kutuya envanter komutu inbox'ı.</summary>
        StockCommands = 5,

        /// <summary>Yazılım güncelleme kanalı. Yetenek sürümü 0 bildiren eski kutu yazılımını kendisi güncelleyemez; elle kurulur.</summary>
        SoftwareRollout = 6,

        /// <summary>LAN sertifikası yenileme kanalı. Yetenek sürümü 0 bildiren eski kutu bu kanalda olgu üretmez; bulut kanalı Unknown gösterir.</summary>
        CertificateRotation = 7,

        BootstrapRecovery = 8
    }

    /// <summary>
    /// Bulutun HESAPLADIĞI kanal durumu. Kutu durum bildirmez; yalnız olguları
    /// (uygulanan sürüm, deneme/başarı zamanı, hata kodu, kuyruk sayıları) bildirir.
    ///
    /// <para>
    /// Öncelik sırası tek yerde tanımlıdır (<c>BranchBoxChannelHealthEvaluator</c>):
    /// <c>Unknown → Blocked → Failed → Stale → CatchingUp → Healthy</c>. Sayısal değerler
    /// "kötüden iyiye" sıralıdır; bir kutunun en kötü kanalı <c>Min</c> ile bulunur.
    /// </para>
    /// </summary>
    public enum BranchBoxChannelState
    {
        /// <summary>Bilgi yok: kanal hiç raporlanmamış ya da kutu bu kanalı henüz desteklemiyor.</summary>
        Unknown = 0,

        /// <summary>Kendiliğinden düzelmeyecek, müdahale isteyen iş var (dead-letter / elle müdahale).</summary>
        Blocked = 1,

        /// <summary>Son deneme başarısız; kutu yeniden deniyor.</summary>
        Failed = 2,

        /// <summary>Eşik süresince ilerleme yok ya da kanal raporu eskidi.</summary>
        Stale = 3,

        /// <summary>Hedefin gerisinde ama eşik içinde; yetişiyor.</summary>
        CatchingUp = 4,

        Healthy = 5
    }

    public static class BranchBoxChannelHealthConsts
    {
        /// <summary>
        /// Heartbeat sözleşme sürümü. 1 = yalnız düz alanlar (kanal raporu üretmeyen eski kutular
        /// bu alanı hiç göndermez, 0 gelir); 2 = düz alanlar + <c>Channels</c>.
        /// </summary>
        public const int HeartbeatProtocolVersion = 2;

        /// <summary>Tek heartbeat'te kabul edilen azami kanal raporu sayısı.</summary>
        public const int MaxChannelCount = 12;

        public const int MaxAppliedVersionLength = 128;

        /// <summary>Hata KODU; serbest metin değil (ör. <c>Sync:Catalog:FeedGap</c>).</summary>
        public const int MaxErrorCodeLength = 128;

        /// <summary>
        /// Kısa, maskelenmiş özet. Ayrıntı kutunun kendi günlüğünde <see cref="MaxCorrelationIdLength"/>
        /// uzunluğundaki korelasyon kimliğiyle aranır; buluta ayrıntılı hata metni taşınmaz.
        /// </summary>
        public const int MaxErrorSummaryLength = 256;

        public const int MaxCorrelationIdLength = 64;

        /// <summary>
        /// v2 heartbeat gövdesinin sert üst sınırı. Kanal raporları kompakt tutulur; sınır bir
        /// kutunun hatalı ya da kötü niyetli olarak bulutu şişirmesini engeller.
        /// </summary>
        public const int MaxHeartbeatPayloadBytes = 16 * 1024;

        /// <summary>Kutu + kanal başına tutulan azami geçmiş kaydı; eskiler budanır.</summary>
        public const int MaxHistoryPerChannel = 50;
    }

    /// <summary>
    /// Kutunun tek bir kanal için bildirdiği olgular. Hem heartbeat DTO'su hem
    /// bulut projeksiyonu bu şekli kullanır (<c>BranchBoxBootstrapTelemetry</c> ile aynı gerekçe).
    ///
    /// <para>
    /// <b>Hedef (target) burada YOKTUR:</b> kutunun "şu sürüme yetişmem gerekiyor" demesine
    /// güvenilmez; hedef bulutta, bulutun kendi kaynağından hesaplanır. Kutu yalnız elinde ne
    /// olduğunu söyler.
    /// </para>
    ///
    /// <para>
    /// <b>Sızıntı sınırı:</b> PIN, kimlik sırrı, payload gövdesi, sertifika anahtarı bu nesneye
    /// girmez. Hata için kod + kısa maskelenmiş özet + korelasyon kimliği taşınır.
    /// </para>
    /// </summary>
    public class BranchBoxChannelReport
    {
        public BranchBoxChannel Channel { get; set; }

        /// <summary>
        /// Kutunun bu kanal için desteklediği rapor sürümü. <c>0</c> = kanal tanınıyor ama kutunun
        /// sürümü bu kanalda olgu üretemiyor; bulut bunu <c>Unknown</c> gösterir.
        /// </summary>
        [Range(0, 1000)]
        public int CapabilityVersion { get; set; }

        /// <summary>Uygulanan sürüm/özet (ayna kanallarda içerik özeti, katalogda sürüm damgası).</summary>
        [StringLength(BranchBoxChannelHealthConsts.MaxAppliedVersionLength)]
        public string? AppliedVersion { get; set; }

        /// <summary>Change-feed kanallarında uygulanan son sıra.</summary>
        [Range(0, long.MaxValue)]
        public long? AppliedSequence { get; set; }

        /// <summary>Change-feed nesli; buluttaki akışın nesliyle tutmuyorsa tam yeniden eşitleme gerekir.</summary>
        public Guid? Generation { get; set; }

        public DateTime? LastAttemptAt { get; set; }

        public DateTime? LastSuccessAt { get; set; }

        /// <summary>
        /// Son başarının üzerinden geçen süre, <b>kutunun kendi saatiyle</b> ölçülmüş. İki uç da
        /// aynı saatten okunduğu için saat sapmasından etkilenmez; bulut bayatlığı buna ve kendi
        /// alım zamanına bakarak hesaplar, kutunun mutlak zamanına değil.
        /// </summary>
        [Range(0, long.MaxValue)]
        public long? AgeSeconds { get; set; }

        [Range(0, int.MaxValue)]
        public int ConsecutiveFailureCount { get; set; }

        [StringLength(BranchBoxChannelHealthConsts.MaxErrorCodeLength)]
        public string? ErrorCode { get; set; }

        [StringLength(BranchBoxChannelHealthConsts.MaxErrorSummaryLength)]
        public string? ErrorSummary { get; set; }

        [StringLength(BranchBoxChannelHealthConsts.MaxCorrelationIdLength)]
        public string? CorrelationId { get; set; }

        [Range(0, int.MaxValue)]
        public int PendingCount { get; set; }

        [Range(0, long.MaxValue)]
        public long? OldestPendingAgeSeconds { get; set; }

        [Range(0, int.MaxValue)]
        public int DeadLetterCount { get; set; }

        /// <summary>Kutu tam yeniden eşitleme gerektiğini biliyor (ör. bootstrap kurtarma).</summary>
        public bool FullResyncRequired { get; set; }

        /// <summary>
        /// Kutunun tanımadığı için atladığı kayıt sayısı (kutu yeniden başlayana kadar birikimli).
        /// Kanal raporu üretmeyen ya da bu alanı bilmeyen eski kutuda 0 gelir.
        /// </summary>
        [Range(0, int.MaxValue)]
        public int SkippedRecordCount { get; set; }

        /// <summary>
        /// Kutunun tanımadığı enum değeri taşıyan, ama değeri olduğu gibi yazdığı kayıtların sayısı
        /// (kutu yeniden başlayana kadar birikimli).
        /// </summary>
        [Range(0, int.MaxValue)]
        public int UnknownEnumRecordCount { get; set; }
    }
}
