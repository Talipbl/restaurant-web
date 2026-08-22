using System;
using System.Collections.Generic;
using System.Text;

namespace Restaurant.Inventory
{
    public enum UnitType
    {
        Weight = 1,
        Volume = 2,
        Count = 3
    }

    public enum StockTransactionType
    {
        Purchase = 1,      // Satın alma
        Sale = 2,          // Satış (sipariş)
        Adjustment = 3,    // Düzeltme/sayım
        Waste = 4,         // Fire/kayıp
        Return = 5,        // Müşteri iadesi (stok ARTIRIR) - bkz. REST-196: bu anlam DEĞİŞTİRİLMEDİ
        Transfer = 6,      // Şubeler arası transfer (bkz. REST-147/170) - yalnızca StockTransfer belgesi üzerinden oluşur
        Production = 7,    // Üretim/Prep (bkz. REST-175) - bileşen düşümü VE ara ürün girişi için; yalnızca ProductionOrder belgesi üzerinden oluşur
        SupplierReturn = 8 // Tedarikçiye iade (bkz. REST-196) - stok AZALTIR, kabul fiyatı üzerinden değerlenir; yalnızca SupplierReturn belgesi üzerinden oluşur
    }

    /// <summary>
    /// Tedarikçiye iade nedeni (bkz. REST-196). SupplierReturnLine bazında tutulur - tek belgede
    /// farklı malzemelerin farklı nedenleri olabilir (bkz. Order.WasteReason ile aynı granülerlik).
    /// </summary>
    public enum SupplierReturnReasonType
    {
        Damaged = 1,      // Bozuk
        ShortWeight = 2,  // Eksik gramaj
        WrongItem = 3,    // Yanlış ürün
        Expired = 4,      // Tarih geçmiş
        Other = 5         // Diğer - ReasonNote zorunlu
    }

    /// <summary>
    /// Şubeler arası stok transferi (bkz. REST-147/171) belge yaşam döngüsü. Geçerli geçişler:
    /// Taslak -> Gönderildi | İptal
    /// Gönderildi -> TeslimAlındı | İptal
    /// TeslimAlındı / İptal -> terminal, geçiş yok
    /// Gönderildi ile TeslimAlındı arasındaki miktar "yolda" sayılır - hiçbir şubenin stoğunda
    /// görünmez (kaynakta gönderimde düşülür, hedefte ancak teslim almada eklenir).
    /// </summary>
    public enum StockTransferStatus
    {
        Draft = 1,      // Taslak
        Sent = 2,       // Gönderildi
        Received = 3,   // Teslim Alındı
        Cancelled = 4   // İptal
    }

    /// <summary>
    /// Satın alma siparişinin (PurchaseOrder) asıl yaşam döngüsü (bkz. REST-143/153).
    /// Geçerli geçişler (bkz. PurchaseOrder geçiş matrisi):
    /// Taslak -> Onay Bekliyor | İptal
    /// Onay Bekliyor -> Taslak | Onaylandı | İptal
    /// Onaylandı -> Taslak | Gönderildi | İptal
    /// Gönderildi -> Kapalı | İptal
    /// Kapalı / İptal -> terminal, geçiş yok
    /// </summary>
    public enum PurchaseOrderStatus
    {
        Draft = 1,            // Taslak
        PendingApproval = 2,  // Onay Bekliyor
        Approved = 3,         // Onaylandı
        Sent = 4,             // Gönderildi
        Closed = 5,           // Kapalı
        Cancelled = 6         // İptal
    }

    /// <summary>
    /// Otomatik sipariş önerisinde (bkz. REST-145) bir öneri satırı için tedarikçinin nasıl
    /// seçildiği - ekranda gerekçe olarak gösterilir, kullanıcı yine de değiştirebilir.
    /// </summary>
    public enum OrderSuggestionSupplierSelectionReason
    {
        PreferredSupplier = 1,               // Ingredient.PreferredSupplierId, geçerli fiyatı var
        CheapestPrice = 2,                   // Tercih edilen tedarikçi tanımsız, en düşük base-unit fiyat seçildi
        PreferredSupplierHadNoCurrentPrice = 3, // Tercih edilen tedarikçinin güncel fiyatı yok, en düşük fiyata düşüldü
        NoSupplierPriceFound = 4             // Hiçbir tedarikçide geçerli fiyat yok
    }

    /// <summary>
    /// Envanter sayımı (bkz. REST-146) oturum yaşam döngüsü. Geçerli geçişler:
    /// Taslak -> Sayımda | İptal
    /// Sayımda -> Onaylandı | İptal
    /// Onaylandı / İptal -> terminal, geçiş yok
    /// </summary>
    public enum StockCountStatus
    {
        Draft = 1,      // Taslak
        Counting = 2,   // Sayımda
        Approved = 3,   // Onaylandı
        Cancelled = 4   // İptal
    }

    /// <summary>
    /// AB'nin bildirimi zorunlu 14 majör alerjeni. Bitmask - bir malzeme/ürün
    /// birden fazla alerjen taşıyabilir, tek bir `long` kolonda saklanır.
    /// </summary>
    [Flags]
    public enum AllergenType : long
    {
        None = 0,
        Gluten = 1 << 0,
        Crustaceans = 1 << 1,
        Eggs = 1 << 2,
        Fish = 1 << 3,
        Peanuts = 1 << 4,
        Soybeans = 1 << 5,
        Milk = 1 << 6,
        Nuts = 1 << 7,
        Celery = 1 << 8,
        Mustard = 1 << 9,
        Sesame = 1 << 10,
        Sulphites = 1 << 11,
        Lupin = 1 << 12,
        Molluscs = 1 << 13
    }
}
