using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Sync.Dtos
{
    /// <summary>
    /// bkz. REST-319 - kutunun paket isteği.
    ///
    /// <para>
    /// Kiracı ve şube istekte <b>TAŞINMAZ</b>: kutunun bulut kaydından okunur (katalog/kimlik
    /// kanallarıyla aynı sözleşme). İstemcinin söylediğine güvenmek, çalınmış bir kutu sırrıyla
    /// başka şubenin bir yıllık geçmişini indirmeye kapı açardı.
    /// </para>
    /// </summary>
    public class BootstrapPackageRequestDto
    {
        [Required]
        public Guid BoxId { get; set; }

        /// <summary>Kutunun kimlik sırrı; provizyonda bir kez verilir, bulutta yalnızca hash'i durur.</summary>
        [Required]
        public string Credential { get; set; } = string.Empty;
    }

    /// <summary>bkz. REST-319 - tek bir chunk'ın istenmesi.</summary>
    public class BootstrapChunkRequestDto : BootstrapPackageRequestDto
    {
        /// <summary>
        /// Hangi paketten. Kutu manifestten okuduğu değeri gönderir; sunucu bunu kutunun
        /// indirebileceği paketle karşılaştırır, böylece eski bir paketin chunk'ı yeni pakete
        /// karışamaz.
        /// </summary>
        [Required]
        public Guid PackageId { get; set; }

        [Required]
        public string SectionName { get; set; } = string.Empty;

        public int ChunkIndex { get; set; }
    }

    /// <summary>
    /// bkz. REST-319 - indirilen chunk. Gövde ayrıca <b>bölüm</b> seviyesinde manifestteki
    /// özetle doğrulanır; chunk tek başına doğru olsa bile bölüm eksikse uygulanmaz.
    /// </summary>
    public class BootstrapChunkDto
    {
        public Guid PackageId { get; set; }

        public string SectionName { get; set; } = string.Empty;

        public int ChunkIndex { get; set; }

        public int ChunkCount { get; set; }

        /// <summary>Sıkıştırılmış içeriğin bu parçası.</summary>
        public byte[] Content { get; set; } = Array.Empty<byte>();
    }

    /// <summary>
    /// bkz. REST-319 - kutunun "paketi uyguladım" raporu; Ready kapısının girdisi.
    ///
    /// <para>
    /// Kutu yalnız <b>ne uyguladığını</b> söyler; neyin yeterli olduğuna bulut karar verir. Rapor
    /// manifestle ve kapsam kayıt defteriyle karşılaştırılır — kutunun "hazırım" demesi tek başına
    /// hiçbir şey ifade etmez.
    /// </para>
    /// </summary>
    public class BootstrapCompletionDto : BootstrapPackageRequestDto
    {
        [Required]
        public Guid PackageId { get; set; }

        /// <summary>Kutunun fiilen uyguladığı bölümler ve her birinde yazılan kayıt sayısı.</summary>
        public List<BootstrapSectionReportDto> Sections { get; set; } = new();

        /// <summary>
        /// Kimlik kanalı tam snapshot'ı bitirdi mi (sayfa sınırına takılmadan). Kullanıcı, rol,
        /// izin, şube ağacı ve PIN pakete girmez, bu kanalla gelir (karar b).
        /// </summary>
        public bool IsIdentityComplete { get; set; }

        /// <summary>
        /// Katalog kanalı tam snapshot'ı bitirdi mi. Katalog pakete girmez; ürün, menü,
        /// kampanya, kombo ve modifiye tanımları bu kanalla gelir.
        /// </summary>
        public bool IsCatalogComplete { get; set; }
    }

    public class BootstrapSectionReportDto
    {
        [Required]
        public string Name { get; set; } = string.Empty;

        public long AppliedRecordCount { get; set; }
    }

    /// <summary>bkz. REST-319 - Ready kapısının kararı.</summary>
    public class BootstrapCompletionResultDto
    {
        /// <summary>Kutu <c>Ready</c> oldu mu (ya da zaten öyleydi).</summary>
        public bool IsReady { get; set; }

        /// <summary>Reddedildiyse maskelenmiş sebep kodu; kişisel veri veya payload taşımaz.</summary>
        public string? FailureCode { get; set; }

        /// <summary>Registry'nin zorunlu saydığı ama pakette bulunmayan bölümler.</summary>
        public List<string> MissingSections { get; set; } = new();
    }

    /// <summary>bkz. REST-319 - yöneticinin paket üretim isteği.</summary>
    public class PrepareBootstrapPackageDto
    {
        [Required]
        public Guid BoxId { get; set; }
    }

    /// <summary>
    /// bkz. REST-321 - yarıda kalan geçişten çıkış isteği. Gerekçe <b>zorunludur</b>: şubeyi
    /// kapatan ve açan kararın neden verildiği denetim izinde kalmalı (kabul kriteri 2).
    /// </summary>
    public class AbortCutoverDto
    {
        [Required]
        public Guid BoxId { get; set; }

        [Required]
        [StringLength(512)]
        public string Reason { get; set; } = string.Empty;
    }

    /// <summary>
    /// bkz. REST-319 - geçiş önkoşullarının durumu. Yönetim ekranı "neyi kapatmam gerekiyor"
    /// sorusunu buradan cevaplar; kayıt kimliği veya adisyon içeriği taşımaz.
    /// </summary>
    public class BootstrapCutoverReadinessDto
    {
        public int OpenOrderCount { get; set; }

        public int OpenCashSessionCount { get; set; }

        public bool IsBusinessDayOpen { get; set; }

        public bool IsSatisfied { get; set; }
    }
}
