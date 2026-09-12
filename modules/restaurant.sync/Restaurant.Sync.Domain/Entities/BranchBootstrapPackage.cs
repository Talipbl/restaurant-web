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
    /// bkz. REST-319 - bir kutu için üretilmiş başlangıç paketinin bulut tarafındaki kaydı.
    ///
    /// <para>
    /// Entity <b>manifesti</b> tutar, payload'ı değil: bölümlerin sıkıştırılmış içeriği ABP
    /// BlobStoring'de durur ve buradaki özetlerle doğrulanır. Payload'ı satıra koymak, bir yılık
    /// sipariş geçmişini tek bir veritabanı alanına sıkıştırmak demek olurdu.
    /// </para>
    ///
    /// <para>
    /// Paket <b>materyalize edilir</b>, canlı sorgudan üretilmez: aynı chunk yeniden istendiğinde
    /// aynı byte'lar dönmeli ki SHA-256 doğrulaması anlam taşısın (bkz. ADR 2026-09-09).
    /// </para>
    /// </summary>
    public class BranchBootstrapPackage : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid? TenantId { get; set; }

        /// <summary>Paketin hazırlandığı şube. Kutu bunu kendi kapsamıyla karşılaştırır.</summary>
        public Guid OrganizationUnitId { get; set; }

        /// <summary>Paketin ait olduğu kutu. Başka kutu bu paketi indiremez.</summary>
        public Guid BranchBoxId { get; private set; }

        public BootstrapPackageStatus Status { get; private set; }

        public int ProtocolVersion { get; private set; }

        /// <summary>Paketi üreten bulutun son uygulanmış EF migration'ı.</summary>
        public string SchemaVersion { get; private set; } = string.Empty;

        /// <summary>
        /// Büyük geçmişin hazırlanmaya başladığı an. Bu noktadan sonraki değişiklikler final
        /// delta ile kapatılır.
        /// </summary>
        public DateTime BaselineWatermark { get; private set; }

        /// <summary>Paketin kapsadığı son an; kutu delta kanallarının damgasını buradan kurar.</summary>
        public DateTime? FinalWatermark { get; private set; }

        public DateTime ExpiresAt { get; private set; }

        public string Compression { get; private set; } = string.Empty;

        /// <summary>Maskelenmiş hata kodu; serbest metin veya payload taşımaz.</summary>
        public string? FailureCode { get; private set; }

        /// <summary>
        /// Bölüm manifestleri. Owned koleksiyon: bölümün paketten ayrı bir yaşamı yoktur ve
        /// paket silinirse bölümleri de gitmelidir.
        /// </summary>
        public ICollection<BranchBootstrapPackageSection> Sections { get; private set; }
            = new List<BranchBootstrapPackageSection>();

        protected BranchBootstrapPackage() { }

        public BranchBootstrapPackage(
            Guid id,
            Guid branchBoxId,
            Guid organizationUnitId,
            int protocolVersion,
            string schemaVersion,
            string compression,
            DateTime baselineWatermark,
            DateTime expiresAt) : base(id)
        {
            BranchBoxId = branchBoxId;
            OrganizationUnitId = organizationUnitId;
            ProtocolVersion = protocolVersion;
            SchemaVersion = Check.NotNullOrWhiteSpace(schemaVersion, nameof(schemaVersion), BranchBootstrapPackageConsts.MaxSchemaVersionLength);
            Compression = Check.NotNullOrWhiteSpace(compression, nameof(compression), BranchBootstrapPackageConsts.MaxCompressionLength);
            BaselineWatermark = baselineWatermark;
            ExpiresAt = expiresAt;
            Status = BootstrapPackageStatus.Preparing;
        }

        /// <summary>
        /// Üretilmiş bir bölümü kaydeder. Aynı bölüm ikinci kez eklenirse ÖNCEKİ değiştirilir:
        /// üretim yeniden denenebilir bir işlemdir ve tekrar üretilen bölüm mükerrer manifest
        /// satırı doğurmamalıdır.
        /// </summary>
        public void AddOrReplaceSection(BranchBootstrapPackageSection section)
        {
            EnsurePreparing();

            var existing = Sections.FirstOrDefault(x => x.Name == section.Name);

            if (existing != null)
            {
                Sections.Remove(existing);
            }

            Sections.Add(section);
        }

        /// <summary>
        /// Paketi indirilebilir hâle getirir. Zorunlu bölümlerin eksiksiz olduğu ÇAĞIRAN
        /// tarafından doğrulanır; entity yalnızca en az bir bölüm ve bir final watermark ister.
        /// </summary>
        public void MarkReady(DateTime finalWatermark)
        {
            EnsurePreparing();

            if (Sections.Count == 0)
            {
                throw new BusinessException(SyncErrorCodes.BootstrapPackageHasNoSections)
                    .WithData("PackageId", Id);
            }

            FinalWatermark = finalWatermark;
            FailureCode = null;
            Status = BootstrapPackageStatus.Ready;
        }

        public void MarkFailed(string failureCode)
        {
            FailureCode = Check.NotNullOrWhiteSpace(
                failureCode, nameof(failureCode), BranchBootstrapPackageConsts.MaxFailureCodeLength);
            Status = BootstrapPackageStatus.Failed;
        }

        /// <summary>
        /// Paketi geçersizleştirir: süresi doldu ya da yerine yenisi üretildi. Yeniden
        /// <c>Ready</c> olamaz — yeni bir paket üretilir.
        /// </summary>
        public void MarkExpired()
        {
            Status = BootstrapPackageStatus.Expired;
        }

        /// <summary>
        /// Paket indirilebilir mi. Süre kontrolü BURADA yapılır: süresi geçmiş bir paketin
        /// uygulanması, aradan geçen zamanda merkezde biriken değişikliği final delta'nın
        /// kapatamaması demektir.
        /// </summary>
        public bool IsDownloadable(DateTime now)
        {
            return Status == BootstrapPackageStatus.Ready && now <= ExpiresAt;
        }

        private void EnsurePreparing()
        {
            if (Status != BootstrapPackageStatus.Preparing)
            {
                throw new BusinessException(SyncErrorCodes.BootstrapPackageNotPreparing)
                    .WithData("PackageId", Id)
                    .WithData("Status", Status.ToString());
            }
        }
    }

    /// <summary>
    /// bkz. REST-319 - paketteki tek bir bölümün manifesti. Kutu her bölümü uyguladıktan sonra
    /// bu değerleri YEREL sayımla karşılaştırır; tutmazsa <c>Ready</c> verilmez.
    ///
    /// <para>
    /// <c>[Owned]</c>: bkz. <c>OrderLine</c> üstündeki açıklama - EF Core'un convention tabanlı
    /// keşfi bu tipi <b>non-deterministik biçimde</b> "owned olmayan" sayabiliyor ve
    /// <c>OwnsMany</c> çağrısı "already configured as non-owned" hatasıyla düşüyor. Aynı model
    /// <c>WebDbContext</c>'te sorunsuz kurulurken <c>SyncDbContext</c>'te patladığı için hata
    /// yalnızca testler çalıştırılınca görülüyor; attribute bunu kesin olarak engelliyor.
    /// </para>
    /// </summary>
    [Owned]
    public class BranchBootstrapPackageSection
    {
        public string Name { get; private set; } = string.Empty;

        public int Sequence { get; private set; }

        /// <summary>Aynı numarayı taşıyan bölümler tek transaction'da uygulanır.</summary>
        public int AtomicGroup { get; private set; }

        public bool IsRequired { get; private set; }

        public long RecordCount { get; private set; }

        public long ByteSize { get; private set; }

        /// <summary>Bölümün sıkıştırılmış içeriğinin SHA-256 özeti (Base64).</summary>
        public string Sha256 { get; private set; } = string.Empty;

        public int ChunkCount { get; private set; }

        /// <summary>Operasyonel geçmiş bölümlerinde kesme tarihi; tam taşınan bölümlerde null.</summary>
        public DateTime? HistoryCutoffUtc { get; private set; }

        protected BranchBootstrapPackageSection() { }

        public BranchBootstrapPackageSection(
            string name,
            int sequence,
            int atomicGroup,
            bool isRequired,
            long recordCount,
            long byteSize,
            string sha256,
            int chunkCount,
            DateTime? historyCutoffUtc)
        {
            Name = Check.NotNullOrWhiteSpace(name, nameof(name), BranchBootstrapPackageConsts.MaxSectionNameLength);
            Sequence = sequence;
            AtomicGroup = atomicGroup;
            IsRequired = isRequired;
            RecordCount = recordCount;
            ByteSize = byteSize;
            Sha256 = Check.NotNullOrWhiteSpace(sha256, nameof(sha256), BranchBootstrapPackageConsts.MaxHashLength);
            ChunkCount = chunkCount;
            HistoryCutoffUtc = historyCutoffUtc;
        }
    }

    public static class BranchBootstrapPackageConsts
    {
        public const int MaxSchemaVersionLength = 256;

        public const int MaxCompressionLength = 32;

        public const int MaxSectionNameLength = 128;

        /// <summary>Base64 kodlanmış SHA-256 için 44 karakter yeter; pay bırakıldı.</summary>
        public const int MaxHashLength = 64;

        public const int MaxFailureCodeLength = 128;

        /// <summary>
        /// Paketin varsayılan ömrü. Kısa tutulmasının sebebi somut: paket beklerken merkezde
        /// biriken değişiklik final delta'nın kapatabileceği hacmi aşar.
        /// </summary>
        public static readonly TimeSpan DefaultLifetime = TimeSpan.FromDays(3);
    }
}
