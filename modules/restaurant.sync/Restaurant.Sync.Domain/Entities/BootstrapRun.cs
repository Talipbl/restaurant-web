using Microsoft.EntityFrameworkCore;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Entities
{
    /// <summary>
    /// Kutunun başlangıç paketini uygulama koşusu.
    ///
    /// <para>
    /// Tablo ortak şemadadır ama <b>bulut veritabanında boş kalır</b>: koşu kutunun kendi
    /// ilerlemesidir, bulut onu heartbeat'ten öğrenir (aynı desen: <c>CatalogSyncState</c>).
    /// </para>
    ///
    /// <para>
    /// Koşunun kalıcı olmasının tek sebebi <b>dayanıklılık</b>: ağ veya süreç kesintisinden sonra
    /// işlem son doğrulanmış checkpoint'ten devam etmeli, baştan başlamamalıdır.
    /// Bellekte tutulan bir ilerleme, tam da kurtarılması gereken durumda kaybolurdu.
    /// </para>
    /// </summary>
    public class BootstrapRun : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        /// <summary>Uygulanan paket. Aynı paket için ikinci bir koşu açılmaz; mevcut koşu devam eder.</summary>
        public Guid PackageId { get; private set; }

        public Guid BranchBoxId { get; private set; }

        public BootstrapRunStatus Status { get; private set; }

        /// <summary>Paketin sözleşme sürümü; kutunun desteklediğiyle eşleşmezse koşu hiç başlamaz.</summary>
        public int ProtocolVersion { get; private set; }

        public string SchemaVersion { get; private set; } = string.Empty;

        public DateTime StartedAt { get; private set; }

        public DateTime? CompletedAt { get; private set; }

        /// <summary>Maskelenmiş hata kodu; payload veya kişisel veri taşımaz.</summary>
        public string? FailureCode { get; private set; }

        /// <summary>
        /// Paketin kapsadığı son an (<c>manifest.FinalWatermark</c>). Kutu delta
        /// kanallarının <c>Since</c> damgasını buradan kurar; buluta da heartbeat ile bildirilir,
        /// çünkü "kutu hangi ana kadar olan veriye sahip" sorusunun tek cevabı budur. Manifestin
        /// kendisi diskteki chunk'larla birlikte silinebildiği için koşuda saklanıyor.
        /// Bu alan eklenmeden önce açılmış koşularda <c>null</c>.
        /// </summary>
        public DateTime? FinalWatermark { get; private set; }

        /// <summary>
        /// Bölüm bazında ilerleme. Owned koleksiyon: checkpoint'in koşudan ayrı bir yaşamı yoktur.
        /// </summary>
        public ICollection<BootstrapCheckpoint> Checkpoints { get; private set; }
            = new List<BootstrapCheckpoint>();

        protected BootstrapRun() { }

        public BootstrapRun(
            Guid id,
            Guid packageId,
            Guid branchBoxId,
            Guid organizationUnitId,
            int protocolVersion,
            string schemaVersion,
            DateTime startedAt,
            DateTime? finalWatermark = null) : base(id)
        {
            PackageId = packageId;
            BranchBoxId = branchBoxId;
            OrganizationUnitId = organizationUnitId;
            ProtocolVersion = protocolVersion;
            SchemaVersion = Check.NotNullOrWhiteSpace(schemaVersion, nameof(schemaVersion), BootstrapRunConsts.MaxSchemaVersionLength);
            StartedAt = startedAt;
            FinalWatermark = finalWatermark;
            Status = BootstrapRunStatus.Running;
        }

        /// <summary>Bölümün checkpoint'i; yoksa oluşturur.</summary>
        public BootstrapCheckpoint GetOrAddCheckpoint(string sectionName)
        {
            var existing = Checkpoints.FirstOrDefault(x => x.SectionName == sectionName);

            if (existing != null)
            {
                return existing;
            }

            var checkpoint = new BootstrapCheckpoint(sectionName);
            Checkpoints.Add(checkpoint);

            return checkpoint;
        }

        /// <summary>Bölüm eksiksiz uygulandı mı — kesintiden sonra nereden devam edileceğini bu söyler.</summary>
        public bool IsSectionApplied(string sectionName)
        {
            return Checkpoints.FirstOrDefault(x => x.SectionName == sectionName)?.IsApplied == true;
        }

        /// <summary>
        /// Yeniden deneme. Önceki hata kodu temizlenir; uygulanmış bölümlerin checkpoint'leri
        /// <b>korunur</b> — devam etmenin anlamı budur.
        /// </summary>
        public void Resume(DateTime now)
        {
            if (Status == BootstrapRunStatus.Completed)
            {
                throw new BusinessException(SyncErrorCodes.BootstrapRunAlreadyCompleted)
                    .WithData("RunId", Id);
            }

            FailureCode = null;
            Status = BootstrapRunStatus.Running;
            StartedAt = now;
        }

        /// <summary>
        /// Koşu bu alan eklenmeden önce açılmışsa watermark boştur; paket aynı olduğu
        /// için manifestteki değer sonradan doldurulabilir. Dolu bir değer <b>değiştirilmez</b>:
        /// koşunun kapsadığı an, koşuyu açan manifeste aittir.
        /// </summary>
        public void EnsureFinalWatermark(DateTime finalWatermark)
        {
            FinalWatermark ??= finalWatermark;
        }

        public void MarkCompleted(DateTime now)
        {
            Status = BootstrapRunStatus.Completed;
            CompletedAt = now;
            FailureCode = null;
        }

        public void MarkFailed(string failureCode)
        {
            Status = BootstrapRunStatus.Failed;
            FailureCode = Check.NotNullOrWhiteSpace(
                failureCode, nameof(failureCode), BootstrapRunConsts.MaxFailureCodeLength);
        }
    }

    /// <summary>
    /// Tek bir bölümün uygulanma ilerlemesi.
    ///
    /// <para>
    /// <c>[Owned]</c>: EF Core'un convention keşfi bu tipi non-deterministik biçimde "owned
    /// olmayan" sayabiliyor ve <c>OwnsMany</c> "already configured as non-owned" ile düşüyor —
    /// üstelik yalnız BAZI DbContext'lerde, yani build ve migration yeşil kalırken
    /// (bkz. <c>BranchBootstrapPackageSection</c>, <c>OrderLine</c>).
    /// </para>
    /// </summary>
    [Owned]
    public class BootstrapCheckpoint
    {
        public string SectionName { get; private set; } = string.Empty;

        /// <summary>
        /// Doğrulanmış olarak indirilmiş chunk sayısı. Kesintide indirme buradan devam eder;
        /// özeti tutmayan bir chunk bu sayacı ilerletmez.
        /// </summary>
        public int DownloadedChunkCount { get; private set; }

        /// <summary>Bölüm eksiksiz uygulandı mı.</summary>
        public bool IsApplied { get; private set; }

        /// <summary>
        /// Kalıcı olmuş partilerin kayıt toplamı; bölüm uygulanmadan önce de parti parti artar.
        /// Kesintiden sonra devam noktası buradan türetilir: kutu akışı baştan okur ve bu sayıya
        /// ulaşana kadar kök gruplarını yazmadan atlar. Bölüm sonunda manifestteki sayıyla
        /// karşılaştırılır; tutmazsa <c>Ready</c> verilmez.
        /// </summary>
        public long AppliedRecordCount { get; private set; }

        /// <summary>Son kalıcı partinin zamanı; bölüm uygulandıysa bölümün tamamlandığı an.</summary>
        public DateTime? AppliedAt { get; private set; }

        protected BootstrapCheckpoint() { }

        public BootstrapCheckpoint(string sectionName)
        {
            SectionName = Check.NotNullOrWhiteSpace(
                sectionName, nameof(sectionName), BootstrapRunConsts.MaxSectionNameLength);
        }

        /// <summary>
        /// Özeti doğrulanmış bir chunk indirildi. Sayaç <b>yalnız ileri</b> gider: aynı chunk
        /// tekrar indirilirse ilerleme değişmez, çünkü tekrar teslim idempotent olmalıdır.
        /// </summary>
        public void RecordDownloadedChunk(int chunkIndex)
        {
            if (chunkIndex + 1 > DownloadedChunkCount)
            {
                DownloadedChunkCount = chunkIndex + 1;
            }
        }

        /// <summary>
        /// Bir parti kalıcı oldu. Partinin satırlarıyla aynı transaction'da yazılır: toplam her zaman
        /// tam kök gruplarının kayıt sayısının toplamıdır.
        /// </summary>
        public void RecordPartitionApplied(long recordCount, DateTime now)
        {
            AppliedRecordCount += recordCount;
            AppliedAt = now;
        }

        public void MarkApplied(long appliedRecordCount, DateTime now)
        {
            IsApplied = true;
            AppliedRecordCount = appliedRecordCount;
            AppliedAt = now;
        }

        /// <summary>
        /// Bölümün diskteki chunk'ları özeti tutturamadı: indirme baştan yapılacak. Uygulama ilerlemesi
        /// KORUNUR — aynı paketin içeriği yeniden indirildiğinde kalıcı olmuş partiler yine atlanır.
        /// </summary>
        public void ResetDownload()
        {
            DownloadedChunkCount = 0;
        }

        /// <summary>
        /// Bölümü yeniden uygulanabilir hâle getirir. İndirme ilerlemesi KORUNUR — chunk'lar
        /// diskte doğrulanmış hâlde duruyor olabilir; sıfırlanan yalnız uygulama durumudur.
        /// </summary>
        public void ResetApplication()
        {
            IsApplied = false;
            AppliedRecordCount = 0;
            AppliedAt = null;
        }
    }

    public static class BootstrapRunConsts
    {
        public const int MaxSchemaVersionLength = 256;

        public const int MaxSectionNameLength = 128;

        public const int MaxFailureCodeLength = 128;
    }
}
