using Restaurant.Sync.Bootstrap;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Sync.Dtos
{
    /// <summary>Başlangıç paketi sözleşmesinin sürüm sabitleri.</summary>
    public static class BootstrapProtocol
    {
        /// <summary>
        /// Paket sözleşmesinin sürümü. Kutu ile bulut aynı sürümde değilse import
        /// <b>başlamadan</b> reddedilir — yarım uygulanmış bir paket, yerel veriyi tanımsız
        /// bir hâlde bırakır.
        ///
        /// <para>
        /// <b>2</b>: bölüm içeriği tip başına satır listesi değil, kök grup akışıdır
        /// (<c>BootstrapRootGroupStream</c>): her satır bir kök kayıt ve ona bağlı bütün kayıtlar. Kutu
        /// partiyi bu akıştan kendi parti boyutuyla keser.
        /// </para>
        /// </summary>
        public const int Version = 2;

        /// <summary>
        /// Bulutun ürettiği paketi okuyabilen en düşük kutu sürümü. Paket sözleşmesinin taşıma biçimi
        /// değişmeden <see cref="Version"/> artırılırsa bu değer eski kalır; böylece taşıma biçimini
        /// bilen kutu yeni sürümlü paketi de kabul eder. Kutu tarafında bu değerden eski sürümlü paket,
        /// taşıma biçimi farklı olduğu için reddedilir. Sürüm 2 taşıma biçimini değiştirdi: sürüm 1'in
        /// tip başına listesini kök grup akışı bekleyen kutu okuyamaz, sürüm 1 kutusu da akışı okuyamaz.
        /// </summary>
        public const int MinReaderVersion = 2;

        /// <summary>Paketin sıkıştırma biçimi; şimdilik tek değer.</summary>
        public const string GzipCompression = "gzip";
    }

    /// <summary>
    /// Başlangıç paketinin manifesti: kutunun paketi uygulamadan ÖNCE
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
        /// Paketi okuyabilen en düşük kutu sözleşme sürümü. <c>0</c> = alan yok (bu alanı bilmeyen
        /// bulut): kutu o zaman sürümlerin birebir eşit olmasını ister. Alan doluysa kutu, kendi
        /// sürümü bu değere eşit ya da büyükse paketi kabul eder.
        /// </summary>
        public int MinReaderProtocolVersion { get; set; }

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
    /// Manifestteki tek bir bölümün iddiaları. Kutu her bölümü uyguladıktan sonra
    /// bu değerleri YEREL sayımla karşılaştırır; tutmazsa <c>Ready</c> verilmez.
    /// </summary>
    public class BranchBootstrapSectionManifestDto
    {
        [Required]
        public string Name { get; set; } = string.Empty;

        /// <summary>Uygulama sırası. Kutu bu sırayı değiştirmez; sıra FK bağımlılık grafiğinden gelir.</summary>
        public int Sequence { get; set; }

        /// <summary>
        /// Uygulama sırasının birinci anahtarı (sonra <see cref="Sequence"/>): FK ile birbirine bağlı bölümler
        /// aynı grupta, bağımlı oldukları gruptan sonra gelir. Transaction sınırı DEĞİLDİR: kutu her bölümü
        /// partiler hâlinde, her partiyi kendi transaction'ında yazar; kesilen aktarım kalıcı olmuş son
        /// partiden sonraki partiden sürer.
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
        /// Bölümün kaç chunk'a bölündüğü (en fazla 4 MB). Chunk'ların ayrı özeti yoktur: kutu chunk'ları
        /// diske indirir ve <see cref="Sha256"/>'yı bütün bölüm için, hiçbir parti yazılmadan önce doğrular.
        /// Tutmazsa indirme sıfırlanır ve bölümden hiçbir şey uygulanmaz.
        /// </summary>
        public int ChunkCount { get; set; }

        /// <summary>
        /// Operasyonel geçmiş bölümlerinde bu tarihten eskisi taşınmaz
        /// (varsayılan 12 ay). Katalog, reçete ve tanım bölümlerinde <c>null</c>'dır: tam taşınır,
        /// çünkü pencerelenirse eski sipariş çözülemez hâle gelir.
        /// </summary>
        public DateTime? HistoryCutoffUtc { get; set; }
    }
}
