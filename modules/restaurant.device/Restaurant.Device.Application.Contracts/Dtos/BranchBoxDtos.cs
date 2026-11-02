using Restaurant.Devices.Bootstrap;
using Restaurant.Devices.Certificates;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Enums;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Auditing;

namespace Restaurant.Devices.Dtos
{
    /// <summary>Kutunun bulut kaydı ve son bilinen sağlığı.</summary>
    public class BranchBoxDto : EntityDto<Guid>
    {
        public Guid OrganizationUnitId { get; set; }

        public string? OrganizationUnitName { get; set; }

        public string Name { get; set; }

        public BranchBoxStatus Status { get; set; }

        /// <summary>Kademeli dağıtım halkası.</summary>
        public Rollout.BranchBoxRing Ring { get; set; }

        /// <summary>Şubenin yazma otoritesinin kutuya geçtiği an; aktive edilmediyse null.</summary>
        public DateTime? ActivatedAt { get; set; }

        /// <summary>Son başlangıç aktarımı denemesinin maskelenmiş hata kodu.</summary>
        public string? BootstrapFailureCode { get; set; }

        /// <summary>Durumun en son değiştiği an ("ne zamandır bu durumda").</summary>
        public DateTime? BootstrapStateChangedAt { get; set; }

        /* ----------------------------------------
         * Kutunun heartbeat ile bildirdiği aktarım ilerlemesi.
         * Kutu bu alanları hiç göndermediyse (eski sürüm) hepsi boş/sıfırdır.
         * ---------------------------------------- */

        public Guid? BootstrapRunPackageId { get; set; }

        public BranchBoxBootstrapRunStatus? BootstrapRunStatus { get; set; }

        public int BootstrapRunAppliedSectionCount { get; set; }

        public long BootstrapRunAppliedRecordCount { get; set; }

        /// <summary>O an işlenen bölümün adı; bölüm İÇERİĞİ taşınmaz.</summary>
        public string? BootstrapRunCurrentSectionName { get; set; }

        public DateTime? BootstrapRunStartedAt { get; set; }

        /// <summary>En son bölümün uygulandığı an; aktarımın takılıp takılmadığı buradan görülür.</summary>
        public DateTime? BootstrapRunLastAppliedAt { get; set; }

        /// <summary>Paketin kapsadığı son an.</summary>
        public DateTime? BootstrapRunWatermark { get; set; }

        /// <summary>Koşunun maskelenmiş hata kodu; <see cref="BootstrapFailureCode"/> ile aynı değildir.</summary>
        public string? BootstrapRunFailureCode { get; set; }

        /// <summary>
        /// Kutunun son heartbeat'i eşiği aştıysa false. **Çevrimdışı olmak bozuk olmak değildir** —
        /// internet kesikken kutu satışa devam eder (bkz. ADR.md).
        /// </summary>
        public bool IsOnline { get; set; }

        public DateTime? LastSeenAt { get; set; }

        public string? ReportedVersion { get; set; }

        public string? OperatingSystem { get; set; }

        /// <summary>Kutu içi cihaz komut kuyruğunun derinliği; birikme sağlık göstergesidir.</summary>
        public int LastQueueDepth { get; set; }

        public int LastTerminalCount { get; set; }

        public string? LastErrorSummary { get; set; }

        public DateTime? CatalogVersion { get; set; }

        public DateTime? CatalogLastSuccessAt { get; set; }

        public DateTime? CatalogLastAttemptAt { get; set; }

        public long? CatalogAgeSeconds { get; set; }

        public bool IsCatalogStale { get; set; }

        public int CatalogConsecutiveFailureCount { get; set; }

        public int PendingSyncCommandCount { get; set; }

        public long? OldestPendingSyncCommandAgeSeconds { get; set; }

        public int DeadLetteredSyncCommandCount { get; set; }

        public DateTime? LastCommandSyncSuccessAt { get; set; }

        public BranchBoxClockStatus ClockStatus { get; set; }

        public DateTime? ClockLastSynchronizedAt { get; set; }

        public long? ClockDriftMilliseconds { get; set; }

        public long? ClockRoundTripMilliseconds { get; set; }

        public int ClockBackwardJumpCount { get; set; }

        public DateTime? ClockLastBackwardJumpAt { get; set; }

        public int TerminalClockWarningCount { get; set; }

        public DateTime? RevokedAt { get; set; }

        public string? RevokeReason { get; set; }

        /// <summary>İptal acil yoldan mı yapıldı (aktif kutu kapatıldı mı).</summary>
        public bool IsEmergencyRevoked { get; set; }

        /// <summary>
        /// Terminal tarayıcısının açacağı adresler (<c>https://ad:port/app</c>); ekran QR kodunu ilkinden
        /// çizer. Kutu adresini bildirmemişse ya da kullanıcı şubeye erişemiyorsa boştur.
        /// </summary>
        public List<string> TerminalAddresses { get; set; } = new();

        /* ----------------------------------------
         * ŞUBENİN durumu; kutu kaydından DEĞİL BranchOperationState'ten gelir.
         * Ayrı okunmalarının sebebi: "kutu Active" ile "şubenin sahibi bu kutu" iki ayrı
         * kayıttır ve yönetim ekranı ikisinin ayrıştığı anı (kurtarma bekleyen şube) görmelidir.
         * ---------------------------------------- */

        /// <summary>Şubenin yazma otoritesi şu an bu kutuda mı.</summary>
        public bool IsBranchAuthorityHeld { get; set; }

        /// <summary>Şube kutu geçişi için kilitli mi; kilitliyse şube satış yapamaz.</summary>
        public bool IsCutoverLocked { get; set; }

        /// <summary>Şube acil iptalden sonra kurtarma bekliyor mu; bekliyorsa yeni kutu aktive edilemez.</summary>
        public bool IsRecoveryRequired { get; set; }

        public DateTime? RecoveryRequiredAt { get; set; }

        public string? RecoveryReason { get; set; }
    }

    /// <summary>
    /// Şubenin sahipliğini değiştiren bir operasyonun izi. Sır taşımaz:
    /// ne enrollment token'ı ne kimlik sırrı ne de hash'leri.
    /// </summary>
    public class BranchBoxLifecycleAuditLogDto : EntityDto<Guid>
    {
        public Guid BranchBoxId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public BranchBoxLifecycleOperation Operation { get; set; }

        public bool IsSuccessful { get; set; }

        /// <summary>Reddedilme sebebinin hata kodu; başarılı denemede null.</summary>
        public string? FailureCode { get; set; }

        public string? Reason { get; set; }

        /// <summary>
        /// Eylemi host mu kiracı mı yaptı. <see cref="CreatorId"/>'den
        /// çıkarılamaz: iki taraf da aynı kullanıcı tablosunda yaşar.
        /// </summary>
        public BranchBoxActorSide ActorSide { get; set; }

        /// <summary>Eylemin dayandığı kiracı onayı; onaysız yollarda null.</summary>
        public Guid? CutoverAuthorizationId { get; set; }

        /// <summary>Eylemin dayandığı başlangıç paketi; ilgisiz yollarda null.</summary>
        public Guid? BootstrapPackageId { get; set; }

        public DateTime CreationTime { get; set; }

        public Guid? CreatorId { get; set; }
    }

    public class CreateBranchBoxDto
    {
        [Required]
        public Guid OrganizationUnitId { get; set; }

        [Required]
        [StringLength(128)]
        public string Name { get; set; }
    }

    /// <summary>
    /// Host kutu kaydını açarken kiracıyı AÇIKÇA belirtir. Host kullanıcısının
    /// <c>TenantId</c>'si null olduğu için ambient kiracıdan çözülemez; belirtilmezse kayıt
    /// host'a ait doğar ve hiçbir kiracı onu göremez.
    /// </summary>
    public class HostCreateBranchBoxDto : CreateBranchBoxDto
    {
        /// <summary>
        /// Kaydın açılacağı kiracı. <c>null</c> host bağlamı demektir ve <b>çok kiracılı bir
        /// kurulumda kullanılmamalıdır</b>: kayıt kiracısız doğar ve hiçbir kiracı onu göremez.
        /// Tek kiracılı kurulumlar ve testler için açık bırakıldı.
        /// </summary>
        public Guid? TenantId { get; set; }
    }

    /// <summary>
    /// Host'un kutu kaydında seçebileceği, bir kiracıya ait şube. Kiracının kendi OU ucu host
    /// bağlamında çalışamadığı için (host kullanıcısının kiracısı istekten değiştirilemez) ayrı
    /// tutulur.
    /// </summary>
    public class BranchBoxOrganizationUnitLookupDto
    {
        public Guid Id { get; set; }

        public string DisplayName { get; set; }

        public string? Code { get; set; }

        public Guid? ParentId { get; set; }
    }

    public class UpdateBranchBoxDto
    {
        [Required]
        [StringLength(128)]
        public string Name { get; set; }
    }

    public class RevokeBranchBoxDto
    {
        /// <summary>İptal gerekçesi zorunludur: kutunun neden kesildiği denetim kaydında kalmalı.</summary>
        [Required]
        [StringLength(512)]
        public string Reason { get; set; }
    }

    /// <summary>
    /// Üretilen sır. Düz metin **yalnızca burada, bir kez** döner; sonra yalnızca hash'i saklandığı
    /// için bir daha okunamaz.
    /// </summary>
    public class BranchBoxSecretDto
    {
        public Guid BoxId { get; set; }

        [DisableAuditing]
        public string Secret { get; set; }

        public DateTime? ExpiresAt { get; set; }
    }

    /// <summary>
    /// Kurulum dosyası (<c>branchbox-install.json</c>): kurulumun kutunun kimlik değerlerini ve
    /// bulut adresini aldığı tek kaynak. Enrollment token'ı dışında sır taşımaz (imza özel
    /// anahtarı, kutunun kalıcı sırrı, SQL parolası yok); token yalnız <c>Pending</c> kutuda
    /// doludur ve her indirme öncekini geçersiz kılar.
    /// </summary>
    public class BranchBoxInstallFileDto
    {
        /// <summary>Dosya biçiminin sürümü; kurulum betiği tanımadığı sürümde durur.</summary>
        public int FormatVersion { get; set; } = BranchBoxInstallFileConsts.FormatVersion;

        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public Guid BoxId { get; set; }

        public string BoxName { get; set; } = string.Empty;

        /// <summary>Kiracının bulut adresi (kök URL, <c>/</c> ile biter).</summary>
        public string CloudBaseUrl { get; set; } = string.Empty;

        /// <summary>Yalnız <c>Pending</c> kutuda dolu; düz metin yalnız bu cevapta döner.</summary>
        [DisableAuditing]
        public string? EnrollmentToken { get; set; }

        public DateTime? EnrollmentTokenExpiresAt { get; set; }

        public DateTime IssuedAt { get; set; }
    }

    /// <summary>Kutu kurulum paketinde seçilebilen sürüm: geri çekilmemiş ve kurulum paketi var.</summary>
    public class BranchBoxInstallableReleaseDto
    {
        public Guid Id { get; set; }

        public string Version { get; set; } = string.Empty;

        public DateTime PublishedAt { get; set; }
    }

    public class GetBranchBoxInstallPackageDto
    {
        [Required]
        public Guid ReleaseId { get; set; }
    }

    public static class BranchBoxInstallFileConsts
    {
        public const int FormatVersion = 1;

        /// <summary>Arayüzün dosyayı kaydettiği ad; kurulum betiği paket klasöründe bu adı arar.</summary>
        public const string FileName = "branchbox-install.json";
    }

    /* ========================================
     * KUTUNUN ÇAĞIRDIĞI UÇ NOKTALAR
     * ======================================== */

    public class EnrollBranchBoxDto
    {
        [Required]
        public Guid BoxId { get; set; }

        [Required]
        [DisableAuditing]
        public string EnrollmentToken { get; set; }
    }

    /// <summary>
    /// Başarılı provizyon sonucu. Sunucudaki kapsam ayrıca döner; kutu bu değerleri kendi sabit
    /// yapılandırmasıyla doğrulamadan kimlik sırrını kalıcılaştırmamalıdır.
    /// </summary>
    public class EnrollBranchBoxResultDto
    {
        public Guid BoxId { get; set; }

        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        [DisableAuditing]
        public string Credential { get; set; }

        /// <summary>
        /// Enrollment SONRASI kutunun durumu. <c>Active</c> ise yazma otoritesi
        /// kutuya geçmiştir; <c>Enrolled</c> ise kutu yalnızca bağlanabilir durumdadır ve satışa
        /// açılmadan önce başlangıç aktarımını tamamlamalıdır. Kutu bu ayrımı bilmek zorunda:
        /// enrollment cevabını "artık satabilirim" diye okumak, aktarım bitmeden şubeyi açardı.
        /// </summary>
        public BranchBoxStatus Status { get; set; }
    }

    /// <summary>
    /// Kutunun sağlık bildirimi. Heartbeat **komut taşımaz**: kuyruk kutudadır ve buluttan
    /// çekilmez (bkz. ADR.md). Buraya gelen yalnızca durumdur.
    /// </summary>
    public class BranchBoxHeartbeatDto
    {
        [Required]
        public Guid BoxId { get; set; }

        /// <summary>Kutunun kimlik sırrı; kullanıcı oturumu yoktur, kutu kendini bununla tanıtır.</summary>
        [Required]
        [DisableAuditing]
        public string Credential { get; set; }

        [StringLength(32)]
        public string? Version { get; set; }

        [StringLength(128)]
        public string? OperatingSystem { get; set; }

        [Range(0, int.MaxValue)]
        public int QueueDepth { get; set; }

        [Range(0, int.MaxValue)]
        public int TerminalCount { get; set; }

        public DateTime? CatalogVersion { get; set; }

        public DateTime? CatalogLastSuccessAt { get; set; }

        public DateTime? CatalogLastAttemptAt { get; set; }

        [Range(0, long.MaxValue)]
        public long? CatalogAgeSeconds { get; set; }

        public bool IsCatalogStale { get; set; }

        [Range(0, int.MaxValue)]
        public int CatalogConsecutiveFailureCount { get; set; }

        [Range(0, int.MaxValue)]
        public int PendingSyncCommandCount { get; set; }

        [Range(0, long.MaxValue)]
        public long? OldestPendingSyncCommandAgeSeconds { get; set; }

        [Range(0, int.MaxValue)]
        public int DeadLetteredSyncCommandCount { get; set; }

        public DateTime? LastCommandSyncSuccessAt { get; set; }

        public DateTime BoxTime { get; set; }

        public BranchBoxClockStatus ClockStatus { get; set; }

        public DateTime? ClockLastSynchronizedAt { get; set; }

        public long? ClockDriftMilliseconds { get; set; }

        public long? ClockRoundTripMilliseconds { get; set; }

        [Range(0, int.MaxValue)]
        public int ClockBackwardJumpCount { get; set; }

        public DateTime? ClockLastBackwardJumpAt { get; set; }

        [Range(0, int.MaxValue)]
        public int TerminalClockWarningCount { get; set; }

        [StringLength(1024)]
        public string? LastErrorSummary { get; set; }

        /// <summary>
        /// Başlangıç aktarımı ilerlemesi. <b>Eski sürüm kutu bunu göndermez</b>;
        /// null gelmesi geçerli bir durumdur ve bulut bunu hataya çevirmez.
        /// </summary>
        public BranchBoxBootstrapTelemetry? Bootstrap { get; set; }

        /// <summary>
        /// Heartbeat sözleşme sürümü. Kanal raporu üretmeyen eski kutu bu alanı göndermez ve değer
        /// 0 gelir; bulut o durumda kanal projeksiyonunu yukarıdaki düz alanlardan türetir.
        /// </summary>
        [Range(0, 1000)]
        public int ProtocolVersion { get; set; }

        /// <summary>
        /// Kanal bazlı raporlar. Düz alanlar geçiş süresince AYRICA gönderilir:
        /// eski bulut yalnız onları okur. <c>null</c> "kanal bilgisi yok" demektir, "kanal yok" değil.
        /// </summary>
        [MaxLength(BranchBoxChannelHealthConsts.MaxChannelCount)]
        public List<BranchBoxChannelReport>? Channels { get; set; }

        /// <summary>
        /// Kutunun yerel ağ IPv4 adresleri; terminal adresi bunlardan kurulur. Adres göndermeyen
        /// eski kutu için <c>null</c> gelir ve bulut bilinen adresi silmez.
        /// </summary>
        [MaxLength(BranchBoxCertificateConsts.MaxReportedLanAddressCount)]
        public List<string>? LanAddresses { get; set; }

        [Range(1, 65535)]
        public int? LanPort { get; set; }
    }

    /// <summary>
    /// Heartbeat cevabı. Kutu buradan iki şey öğrenir: hâlâ tanınıyor mu ve sürümü kabul ediliyor
    /// mu. <see cref="IsRevoked"/> true ise kutu açık vardiyayı tamamlar, sonra yeniden açılmaz.
    /// </summary>
    public class BranchBoxHeartbeatResultDto
    {
        public bool Accepted { get; set; }

        /// <summary>Kutu iptal edilmiş. "Buluta ulaşamıyorum" ile KARIŞTIRILMAMALIDIR.</summary>
        public bool IsRevoked { get; set; }

        public DateTime ServerTime { get; set; }

        /// <summary>
        /// Kutunun buluttaki güncel durumu. Aktivasyonu yönetici bulutta yapar;
        /// kutunun bunu öğrenebileceği tek düzenli kanal heartbeat'tir. Alan olmasaydı kutu,
        /// aktive edildikten sonra da kendini "aktarım bekliyor" sayıp satışı kapalı tutardı.
        /// </summary>
        public BranchBoxStatus Status { get; set; }
    }
}
