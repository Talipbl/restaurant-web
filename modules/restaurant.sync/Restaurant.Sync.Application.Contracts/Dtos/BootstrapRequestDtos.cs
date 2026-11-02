using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Sync.Dtos
{
    /// <summary>
    /// Kutunun paket isteği.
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

    /// <summary>Tek bir chunk'ın istenmesi.</summary>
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
    /// İndirilen chunk. Gövde ayrıca <b>bölüm</b> seviyesinde manifestteki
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
    /// Kutunun "paketi uyguladım" raporu; Ready kapısının girdisi.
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
        /// izin, şube ağacı ve PIN pakete girmez, bu kanalla gelir.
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

    /// <summary>Ready kapısının kararı.</summary>
    public class BootstrapCompletionResultDto
    {
        /// <summary>Kutu <c>Ready</c> oldu mu (ya da zaten öyleydi).</summary>
        public bool IsReady { get; set; }

        /// <summary>Reddedildiyse maskelenmiş sebep kodu; kişisel veri veya payload taşımaz.</summary>
        public string? FailureCode { get; set; }

        /// <summary>Registry'nin zorunlu saydığı ama pakette bulunmayan bölümler.</summary>
        public List<string> MissingSections { get; set; } = new();
    }

    /// <summary>Host'un tek geçiş eylemi: Geçişi başlat.</summary>
    public class StartCutoverDto
    {
        [Required]
        public Guid BoxId { get; set; }
    }

    /// <summary>Geçişi başlatın kutunun durumuna göre yürüttüğü adım.</summary>
    public enum StartCutoverStep
    {
        /// <summary>Kutu <c>Enrolled</c>/<c>Failed</c> idi: başlangıç paketi hazırlandı, şube kilitlendi.</summary>
        PackagePrepared = 1,

        /// <summary>Kutu <c>Ready</c> idi: aktivasyon yapıldı, şubenin yazma otoritesi kutuda.</summary>
        Activated = 2
    }

    public class StartCutoverResultDto
    {
        public StartCutoverStep Step { get; set; }

        /// <summary>Hazırlanan paket; aktivasyonda <c>null</c>.</summary>
        public Guid? PackageId { get; set; }
    }

    /// <summary>
    /// Yarıda kalan geçişten çıkış isteği. Gerekçe <b>zorunludur</b>: şubeyi
    /// kapatan ve açan kararın neden verildiği denetim izinde kalmalı.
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
    /// Geçişin hazırlık kartı. Yönetim ekranı "neyi kapatmam gerekiyor" sorusunu buradan
    /// cevaplar; kayıt kimliği veya adisyon içeriği taşımaz.
    /// </summary>
    public class BootstrapCutoverReadinessDto
    {
        public int OpenOrderCount { get; set; }

        public int OpenCashSessionCount { get; set; }

        public bool IsBusinessDayOpen { get; set; }

        /// <summary>Kutunun durumu (<c>BranchBoxStatus</c> adı, ör. <c>Enrolled</c>).</summary>
        public string BoxStatus { get; set; } = string.Empty;

        /// <summary>Şubede satış kaydı açık, kendisi ve ürünü aktif varyant sayısı.</summary>
        public int SaleEnabledProductCount { get; set; }

        /// <summary>
        /// Uyarı: satışa açık ürünlerden kutunun 1 adetlik satışta "yetersiz stok" diye
        /// reddedeceklerinin sayısı. Eksi stok açıkken ya da stok takibi kapalıyken <c>null</c>.
        /// </summary>
        public int? InsufficientStockProductCount { get; set; }

        /// <summary>Engellerin kodları (<see cref="BootstrapCutoverBlockers"/>); boşsa geçiş başlatılabilir.</summary>
        public List<string> Blockers { get; set; } = new();

        /// <summary>Engel yok; uyarı bu değeri etkilemez.</summary>
        public bool IsSatisfied { get; set; }
    }

    /// <summary>Hazırlık kartının engel kodları. Ekran metni <see cref="LocalizationKey"/> anahtarındadır.</summary>
    public static class BootstrapCutoverBlockers
    {
        /// <summary>Kutu <c>Enrolled</c>, <c>Failed</c> ya da <c>Ready</c> değil (ör. buluta kaydolmadı).</summary>
        public const string BoxNotEnrolled = "BoxNotEnrolled";

        public const string OpenOrders = "OpenOrders";

        public const string OpenCashSessions = "OpenCashSessions";

        public const string BusinessDayOpen = "BusinessDayOpen";

        /// <summary>Şubede satışa açık ürün yok; kutu hiçbir şey satamazdı.</summary>
        public const string NoSaleEnabledProducts = "NoSaleEnabledProducts";

        public static string LocalizationKey(string code) => "Sync:CutoverBlocker:" + code;
    }
}
