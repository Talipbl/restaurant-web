using Restaurant.Products.Enums;
using Restaurant.Shared.Enums;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Volo.Abp.Auditing;

namespace Restaurant.Sync.Dtos
{
    /// <summary>
    /// bkz. REST-296 - kutunun katalog isteği. Kimlik kutu sırrıyla doğrulanır; kullanıcı oturumu
    /// yoktur (REST-281'deki heartbeat ile aynı sözleşme).
    ///
    /// Kiracı ve şube istekte TAŞINMAZ: kutunun bulut kaydından okunur. İstemcinin söylediğine
    /// güvenmek, çalınmış bir kutu sırrıyla başka şubenin kataloğunu çekmeye kapı açardı.
    /// </summary>
    public class CatalogSyncRequestDto : ISyncChangeFeedRequest
    {
        [Required]
        public Guid BoxId { get; set; }

        /// <summary>Kutunun kimlik sırrı; provizyonda bir kez verilir, bulutta yalnızca hash'i durur.</summary>
        [Required]
        [DisableAuditing]
        public string Credential { get; set; } = string.Empty;

        /// <summary>
        /// Kutunun elindeki katalog sürümü. <c>null</c> ise TAM katalog döner (ilk kurulum veya
        /// kendini onarma turu). Sunucu bu değeri olduğu gibi kullanmaz, bir örtüşme penceresi
        /// kadar geriye alır - bkz. <see cref="CatalogSnapshotDto.Version"/>.
        /// </summary>
        public DateTime? Since { get; set; }

        public Guid? FeedGeneration { get; set; }

        public long? AfterSequence { get; set; }
    }

    /// <summary>
    /// Katalog anlık görüntüsü. Yalnızca <see cref="CatalogSyncRequestDto.Since"/>'dan sonra
    /// değişmiş kayıtları taşır; hiçbir şey değişmemişse listeler boş döner ve kutu tek yaptığı
    /// şey <see cref="Version"/>'ı ilerletmek olur.
    ///
    /// <para>
    /// <b>Silinen kayıtlar da buradadır.</b> Katalog varlıkları soft delete kullandığı için silme
    /// bir UPDATE'tir ve delta'ya girer; her DTO bir <c>IsDeleted</c> bayrağı taşır. Silinmişleri
    /// dışarıda bırakmak, kutunun silmeleri hiç öğrenememesi demek olurdu - merkezde kaldırılan
    /// bir kampanya şubede sonsuza dek uygulanmaya devam ederdi.
    /// </para>
    /// </summary>
    public class CatalogSnapshotDto : ISyncChangeFeedResponse
    {
        /// <summary>Kutu tanındı mı. False ise diğer alanlar anlamsızdır ve listeler boştur.</summary>
        public bool Accepted { get; set; }

        /// <summary>Kutu iptal edilmiş. "Buluta ulaşamıyorum" ile KARIŞTIRILMAMALIDIR.</summary>
        public bool IsRevoked { get; set; }

        public DateTime ServerTime { get; set; }

        /// <summary>
        /// Kutunun bir sonraki istekte <c>Since</c> olarak göndereceği damga. Bu değer SUNUCU
        /// saatinden türer; kutu kendi saatini asla karıştırmaz (bkz. ADR.md → Veri ve saat).
        ///
        /// Kutu bu değeri yalnızca snapshot'ı ATOMİK olarak uyguladıktan sonra kaydetmelidir;
        /// yarım uygulanmış bir katalogla ilerletilirse aradaki değişiklikler sessizce kaybolur.
        /// </summary>
        public DateTime Version { get; set; }

        /// <summary>
        /// Bu yanıt tam katalog mu (<c>Since</c> boştu) yoksa delta mı. Kutu tam snapshot'ta
        /// yerel kataloğu bu içerikle DEĞİŞTİRİR, delta'da ise birleştirir.
        /// </summary>
        public bool IsFullSnapshot { get; set; }

        /// <summary>
        /// Sayfa sınırına takılan kayıt kaldı mı. True ise kutu <see cref="Version"/>'ı kaydedip
        /// hemen tekrar çağırmalıdır. Sürüm her turda ilerlediği için döngü sonludur.
        /// </summary>
        public bool HasMore { get; set; }

        public bool UsesChangeFeed { get; set; }
        public Guid? FeedGeneration { get; set; }
        public long? FromSequence { get; set; }
        public long? ToSequence { get; set; }
        public long? MinAvailableSequence { get; set; }
        public bool ResetRequired { get; set; }
        public List<SyncChangeFeedEnvelopeDto> Changes { get; set; } = new();

        public List<CatalogCategoryDto> Categories { get; set; } = new();

        public List<CatalogProductDto> Products { get; set; } = new();

        public List<CatalogModifierGroupDto> ModifierGroups { get; set; } = new();

        public List<CatalogMenuDto> Menus { get; set; } = new();

        public List<CatalogCampaignDto> Campaigns { get; set; } = new();

        public List<CatalogDepartmentDto> Departments { get; set; } = new();

        public List<CatalogTableDto> Tables { get; set; } = new();
    }

    /// <summary>Her katalog kaydının ortak tabanı: kimlik ve silinme bayrağı.</summary>
    public abstract class CatalogRecordDto
    {
        public Guid Id { get; set; }

        /// <summary>Merkezde silinmiş. Kutu satırı kaldırmaz, "artık satılamaz" işaretler (REST-296).</summary>
        public bool IsDeleted { get; set; }
    }

    public class CatalogCategoryDto : CatalogRecordDto
    {
        public string Name { get; set; } = string.Empty;

        public string Code { get; set; } = string.Empty;

        public Guid? ParentCategoryId { get; set; }

        public string? ColorCode { get; set; }

        public bool IsActive { get; set; }

        public int DisplayOrder { get; set; }

        /// <summary>KDV oranı. Ayrı bir KDV tablosu yok; oran kategori ve üründe taşınır.</summary>
        public decimal? TaxRate { get; set; }
    }

    /// <summary>
    /// Ürün ve altındaki her şey TEK parça hâlinde taşınır: varyantlar, fiyatlar, barkodlar,
    /// şube uygunlukları ve modifiye grubu bağları.
    ///
    /// Bunun sebebi teknik: <c>CampaignProductVariant</c> gibi bazı ilişki tabloları audit alanı
    /// taşımıyor, yani kendi başlarına "ne zaman değişti" sorusuna cevap veremiyorlar. Delta
    /// birimi bu yüzden AGGREGATE ROOT'tur - kök değiştiğinde çocukları da bütün olarak gider.
    /// </summary>
    public class CatalogProductDto : CatalogRecordDto
    {
        public string Name { get; set; } = string.Empty;

        public string Code { get; set; } = string.Empty;

        public string? Description { get; set; }

        public Guid CategoryId { get; set; }

        public string? ImageUrl { get; set; }

        public bool IsAvailableInMenu { get; set; }

        public bool IsActive { get; set; }

        public int DisplayOrder { get; set; }

        public decimal? TaxRate { get; set; }

        public List<CatalogProductVariantDto> Variants { get; set; } = new();

        /// <summary>Ürüne bağlı modifiye grupları (yalnızca kimlik ve sıra).</summary>
        public List<CatalogProductModifierGroupDto> ModifierGroups { get; set; } = new();
    }

    public class CatalogProductVariantDto : CatalogRecordDto
    {
        public string? Name { get; set; }

        public string Code { get; set; } = string.Empty;

        public decimal Price { get; set; }

        public string Currency { get; set; } = string.Empty;

        public string Unit { get; set; } = string.Empty;

        /// <summary>
        /// Mutfak akışı buna bakar: reçete gerektirmeyen ürün (ör. kola) InKitchen/Ready
        /// atlanarak doğrudan Delivered olabilir (bkz. Order.cs, REST-200/201). Reçetenin
        /// KENDİSİ snapshot'a girmez; yalnızca bu mod gerekir.
        /// </summary>
        public ProductStockMode StockMode { get; set; }

        /// <summary>
        /// Stoğa doğrudan bağlı varyantın stok kalemi ve birim başına düşen miktarı. Kutu satışın
        /// stok tüketimini kendisi hesaplar; bunlar inmezse "mutfağa gönder" kutuda çöker
        /// (bkz. REST-341, spec 0003). Reçeteler ayrı kanaldan iner (tanım kanalı).
        /// </summary>
        public Guid? StockIngredientDefinitionId { get; set; }

        public decimal? StockQuantity { get; set; }

        public string? StockUnitCode { get; set; }

        public bool IsActive { get; set; }

        public int DisplayOrder { get; set; }

        public bool IsDefault { get; set; }

        public Guid? DepartmentId { get; set; }

        /// <summary>Şubeye özel fiyatlar (satış kanalı bazlı olabilir).</summary>
        public List<CatalogVariantPriceDto> Prices { get; set; } = new();

        public List<CatalogBarcodeDto> Barcodes { get; set; } = new();

        /// <summary>Kombo/set varyantının alt bileşenleri.</summary>
        public List<CatalogProductComponentDto> Components { get; set; } = new();

        /// <summary>Bu varyantın kutunun şubesinde satışa uygun olup olmadığı.</summary>
        public bool IsAvailableForSale { get; set; }
    }

    public class CatalogVariantPriceDto : CatalogRecordDto
    {
        public SalesChannel? SalesChannel { get; set; }

        public decimal Price { get; set; }
    }

    public class CatalogBarcodeDto : CatalogRecordDto
    {
        public string Value { get; set; } = string.Empty;

        public string NormalizedValue { get; set; } = string.Empty;

        public BarcodeType Type { get; set; }

        public decimal UnitMultiplier { get; set; }

        public bool IsPrimary { get; set; }

        public bool IsActive { get; set; }
    }

    public class CatalogProductModifierGroupDto : CatalogRecordDto
    {
        public Guid ModifierGroupId { get; set; }

        public int DisplayOrder { get; set; }
    }

    public class CatalogProductComponentDto : CatalogRecordDto
    {
        public Guid ComponentProductVariantId { get; set; }

        public decimal Quantity { get; set; }
    }

    public class CatalogModifierGroupDto : CatalogRecordDto
    {
        public string Name { get; set; } = string.Empty;

        public string Code { get; set; } = string.Empty;

        public bool IsRequired { get; set; }

        public ModifierSelectionType SelectionType { get; set; }

        public int DisplayOrder { get; set; }

        public bool IsActive { get; set; }

        public List<CatalogModifierOptionDto> Options { get; set; } = new();
    }

    /// <summary>Modifiye seçeneği ve stok tüketiminde kullanılan hammadde etkileri.</summary>
    public class CatalogModifierOptionDto : CatalogRecordDto
    {
        public string Name { get; set; } = string.Empty;

        public int DisplayOrder { get; set; }

        /// <summary>Kutunun şubesindeki ek ücret ve uygunluk.</summary>
        public bool IsAvailableForSale { get; set; }

        public decimal ExtraCharge { get; set; }

        public List<CatalogModifierIngredientDeltaDto> IngredientDeltas { get; set; } = new();
    }

    public class CatalogModifierIngredientDeltaDto
    {
        public Guid IngredientDefinitionId { get; set; }

        public decimal DeltaQuantity { get; set; }

        public string UnitCode { get; set; } = string.Empty;
    }

    public class CatalogMenuDto : CatalogRecordDto
    {
        public string Name { get; set; } = string.Empty;

        public string Code { get; set; } = string.Empty;

        public TimeOnly? StartTime { get; set; }

        public TimeOnly? EndTime { get; set; }

        public MenuDaysOfWeek ApplicableDays { get; set; }

        public bool IsActive { get; set; }

        public int DisplayOrder { get; set; }

        public List<SalesChannel> SalesChannels { get; set; } = new();

        public List<CatalogMenuItemDto> Items { get; set; } = new();
    }

    public class CatalogMenuItemDto : CatalogRecordDto
    {
        public Guid ProductVariantId { get; set; }

        public int DisplayOrder { get; set; }
    }

    public class CatalogCampaignDto : CatalogRecordDto
    {
        public string Name { get; set; } = string.Empty;

        public string Code { get; set; } = string.Empty;

        public CampaignDiscountType DiscountType { get; set; }

        public decimal DiscountValue { get; set; }

        public TimeOnly? StartTime { get; set; }

        public TimeOnly? EndTime { get; set; }

        public MenuDaysOfWeek ApplicableDays { get; set; }

        public DateTime? ValidFrom { get; set; }

        public DateTime? ValidTo { get; set; }

        public bool IsActive { get; set; }

        public int DisplayOrder { get; set; }

        public List<SalesChannel> SalesChannels { get; set; } = new();

        public List<Guid> ProductVariantIds { get; set; } = new();

        public List<Guid> CategoryIds { get; set; } = new();

        public List<Guid> MenuIds { get; set; } = new();
    }

    public class CatalogDepartmentDto : CatalogRecordDto
    {
        public string Name { get; set; } = string.Empty;

        public bool IsActive { get; set; }

        public int DisplayOrder { get; set; }
    }

    public class CatalogTableDto : CatalogRecordDto
    {
        public string Number { get; set; } = string.Empty;

        public string? Zone { get; set; }
    }
}
