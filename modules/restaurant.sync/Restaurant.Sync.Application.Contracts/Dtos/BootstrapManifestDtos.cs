using Restaurant.Sync.Bootstrap;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Sync.Dtos
{
    /// <summary>bkz. REST-319 - başlangıç paketi sözleşmesinin sürüm sabitleri.</summary>
    public static class BootstrapProtocol
    {
        /// <summary>
        /// Paket sözleşmesinin sürümü. Kutu ile bulut aynı sürümde değilse import
        /// <b>başlamadan</b> reddedilir — yarım uygulanmış bir paket, yerel veriyi tanımsız
        /// bir hâlde bırakır (kabul kriteri 8).
        /// </summary>
        public const int Version = 1;

        /// <summary>Paketin sıkıştırma biçimi; şimdilik tek değer.</summary>
        public const string GzipCompression = "gzip";
    }

    /// <summary>
    /// bkz. REST-319 - başlangıç paketinin manifesti: kutunun paketi uygulamadan ÖNCE
    /// doğrulayabilmesi için gereken her şey.
    ///
    /// <para>
    /// Manifest payload TAŞIMAZ, yalnızca payload hakkındaki iddiaları taşır. Kutu bu iddiaları
    /// indirdiği içerikle karşılaştırır; sayı veya özet tutmazsa paket uygulanmaz. Bu yüzden
    /// manifest ile chunk'lar aynı üretimden gelmek zorundadır — <see cref="PackageId"/> ikisini
    /// birbirine bağlar.
    /// </para>
    /// </summary>
    public class BranchBootstrapManifestDto
    {
        /// <summary>Bu paket üretiminin kimliği. Chunk'lar ve checkpoint'ler buna bağlanır.</summary>
        public Guid PackageId { get; set; }

        /// <summary>
        /// Paketin ait olduğu kutu. Kutu bunu KENDİ kimliğiyle karşılaştırır; tutmuyorsa
        /// <b>kalıcı güvenlik hatası</b> üretir — yanlış şubenin paketi sessizce uygulanamaz.
        /// </summary>
        public Guid BranchBoxId { get; set; }

        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        /// <summary>Sözleşme sürümü; bkz. <see cref="BootstrapProtocol.Version"/>.</summary>
        public int ProtocolVersion { get; set; }

        /// <summary>
        /// Paketi üreten bulutun veritabanı şema sürümü — son uygulanmış EF migration'ının adı.
        /// Kutu kendi şemasıyla karşılaştırır: tek fiziksel şema kararı gereği ikisi aynı olmalıdır
        /// (bkz. ADR.md). Farklıysa import başlamadan durur ve yerel veri değişmez.
        /// </summary>
        public string SchemaVersion { get; set; } = string.Empty;

        /// <summary>
        /// Büyük geçmişin hazırlanmaya başladığı an. Portal bu noktadan sonra çalışmaya devam
        /// eder; aradaki değişiklikler <see cref="FinalWatermark"/> ile kapatılan final delta'da
        /// gelir.
        /// </summary>
        public DateTime BaselineWatermark { get; set; }

        /// <summary>
        /// Paketin kapsadığı son an. Kutu bootstrap bittiğinde katalog/kimlik delta kanallarının
        /// <c>Since</c> damgasını buradan kurar — böylece delta, paketin bittiği yerden devam eder.
        /// </summary>
        public DateTime FinalWatermark { get; set; }

        public DateTime CreatedAt { get; set; }

        /// <summary>
        /// Paketin son kullanma anı. Süresi geçmiş bir paket uygulanmaz: aradan geçen zamanda
        /// merkezde değişen veri, final delta'nın kapatamayacağı kadar birikmiş olabilir.
        /// </summary>
        public DateTime ExpiresAt { get; set; }

        public string Compression { get; set; } = BootstrapProtocol.GzipCompression;

        public BootstrapPackageStatus Status { get; set; }

        /// <summary>
        /// Bölümler, <b>uygulanacakları sırayla</b>. Sıra FK bağımlılık grafiğinden gelir; kutu
        /// bu sırayı değiştirmez.
        /// </summary>
        public List<BranchBootstrapSectionManifestDto> Sections { get; set; } = new();
    }

    /// <summary>
    /// bkz. REST-319 - manifestteki tek bir bölümün iddiaları. Kutu her bölümü uyguladıktan sonra
    /// bu değerleri YEREL sayımla karşılaştırır; tutmazsa <c>Ready</c> verilmez (kabul kriteri 10).
    /// </summary>
    public class BranchBootstrapSectionManifestDto
    {
        [Required]
        public string Name { get; set; } = string.Empty;

        /// <summary>Uygulama sırası. Kutu bu sırayı değiştirmez; sıra FK bağımlılık grafiğinden gelir.</summary>
        public int Sequence { get; set; }

        /// <summary>
        /// Atomik uygulama birimi: aynı numarayı taşıyan bölümler TEK transaction'da uygulanır.
        /// Büyük geçmiş tek uzun transaction'a alınmaz; FK ile birbirine bağlı bölümler
        /// gruplanır, gruplar arasında commit edilir (bkz. REST-319 → dayanıklı aktarım).
        /// </summary>
        public int AtomicGroup { get; set; }

        /// <summary>
        /// Zorunlu bölüm eksik veya doğrulanamazsa kutu <c>Ready</c> olamaz. Opsiyonel bölümün
        /// eksikliği yalnız yerel ekranı sınırlar.
        /// </summary>
        public bool IsRequired { get; set; }

        public long RecordCount { get; set; }

        public long ByteSize { get; set; }

        /// <summary>Bölümün sıkıştırılmış içeriğinin SHA-256 özeti (Base64).</summary>
        [Required]
        public string Sha256 { get; set; } = string.Empty;

        /// <summary>
        /// Bölümün kaç chunk'a bölündüğü. Chunk'lar ayrıca kendi özetleriyle doğrulanır;
        /// bozuk veya sırası bozuk chunk uygulanmaz (kabul kriteri 7).
        /// </summary>
        public int ChunkCount { get; set; }

        /// <summary>
        /// bkz. REST-319 K6 - operasyonel geçmiş bölümlerinde bu tarihten eskisi taşınmaz
        /// (varsayılan 12 ay). Katalog, reçete ve tanım bölümlerinde <c>null</c>'dır: tam taşınır,
        /// çünkü pencerelenirse eski sipariş çözülemez hâle gelir.
        /// </summary>
        public DateTime? HistoryCutoffUtc { get; set; }
    }
}
