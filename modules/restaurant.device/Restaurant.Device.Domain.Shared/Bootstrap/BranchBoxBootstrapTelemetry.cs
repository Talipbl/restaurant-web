using Restaurant.Devices.Enums;
using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Devices.Bootstrap
{
    /// <summary>
    /// Kutunun heartbeat ile bildirdiği başlangıç aktarımı ilerlemesi.
    ///
    /// <para>
    /// <b>Neden tek nesne:</b> <c>RecordHeartbeat</c> zincirinde zaten 23 konumsal parametre var;
    /// sekiz tane daha eklemek çağrı yerlerini okunamaz hâle getirir ve iki komşu <c>DateTime?</c>
    /// parametresinin yer değiştirmesi derleyiciden sessizce geçerdi.
    /// </para>
    ///
    /// <para>
    /// <b>İçeriği:</b> yalnız sayaç, bölüm ADI ve maskelenmiş hata kodu. Kişisel veri, PIN/hash,
    /// payload gövdesi veya serbest metin hata mesajı BURAYA GİRMEZ — telemetri şube verisini
    /// değil, aktarımın ilerleyip ilerlemediğini taşır.
    /// </para>
    ///
    /// <para>
    /// Tip <c>Domain.Shared</c>'dedir: heartbeat DTO'su ve <c>BranchBox</c> entity'si aynı şekli kullanır.
    /// </para>
    /// </summary>
    public class BranchBoxBootstrapTelemetry
    {
        /// <summary>Uygulanan paket; kutuda hiç koşu yoksa <c>null</c>.</summary>
        public Guid? PackageId { get; set; }

        /// <summary>Koşunun durumu; kutuda hiç koşu yoksa <c>null</c>.</summary>
        public BranchBoxBootstrapRunStatus? RunStatus { get; set; }

        [Range(0, int.MaxValue)]
        public int AppliedSectionCount { get; set; }

        /// <summary>Kutuda kalıcı olmuş kayıt toplamı; uygulanmakta olan bölümün kalıcı partileri dâhil.</summary>
        [Range(0, long.MaxValue)]
        public long AppliedRecordCount { get; set; }

        /// <summary>İndirmesi başlamış ama henüz uygulanmamış bölümün ADI; yoksa <c>null</c>.</summary>
        [StringLength(128)]
        public string? CurrentSectionName { get; set; }

        /// <summary>Koşunun başladığı an; "ne zamandır sürüyor" sorusu buna bakar.</summary>
        public DateTime? StartedAt { get; set; }

        /// <summary>
        /// En son partinin kalıcı olduğu an. <see cref="StartedAt"/> eski ve bu değer de
        /// ilerlemiyorsa aktarım takılmıştır — ekranın "Syncing" rozetinden okuyamadığı tek şey.
        /// </summary>
        public DateTime? LastAppliedAt { get; set; }

        /// <summary>Paketin kapsadığı son an; kutu hangi ana kadar olan veriye sahip.</summary>
        public DateTime? FinalWatermark { get; set; }

        /// <summary>
        /// Koşunun maskelenmiş hata kodu. <c>BranchBox.BootstrapFailureCode</c> ile AYNI DEĞİLDİR:
        /// o, bulutun kendi durum makinesinin (<c>MarkBootstrapFailed</c>) yazdığı koddur; bu ise
        /// kutunun bildirdiği koşu hatasıdır ve kutu yeniden denerken bulut hâlâ <c>Syncing</c>
        /// görüyor olabilir.
        /// </summary>
        [StringLength(128)]
        public string? FailureCode { get; set; }
    }
}
