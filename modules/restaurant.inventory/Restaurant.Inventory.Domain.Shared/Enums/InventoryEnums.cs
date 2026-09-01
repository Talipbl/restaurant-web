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
        Return = 5,        // Müşteri iadesi; stok artırır.
        Transfer = 6,      // Şubeler arası transfer; yalnızca StockTransfer üzerinden oluşur.
        Production = 7,    // Üretim/Prep; bileşen düşümü ve ara ürün girişi için.
        SupplierReturn = 8 // Tedarikçiye iade; stok azaltır ve kabul fiyatı üzerinden değerlenir.
    }

    /// <summary>
    /// Tedarikçiye iade nedenini belirtir.
    /// SupplierReturnLine bazında tutulur.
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
    /// Şubeler arası stok transferi belge yaşam döngüsü.
    /// Taslak, Gönderildi, TeslimAlındı ve İptal durumları vardır.
    /// </summary>
    public enum StockTransferStatus
    {
        Draft = 1,      // Taslak
        Sent = 2,       // Gönderildi
        Received = 3,   // Teslim Alındı
        Cancelled = 4   // İptal
    }

    /// <summary>
    /// Satın alma siparişinin yaşam döngüsünü belirtir.
    /// Taslak, Onay Bekliyor, Onaylandı, Gönderildi, Kapalı ve İptal durumları vardır.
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
    /// Otomatik sipariş önerisinde tedarikçi seçim nedenini belirtir.
    /// Kullanıcı gerekirse değiştirebilir.
    /// </summary>
    public enum OrderSuggestionSupplierSelectionReason
    {
        PreferredSupplier = 1,               // Ingredient.PreferredSupplierId, geçerli fiyatı var
        CheapestPrice = 2,                   // Tercih edilen tedarikçi tanımsız, en düşük base-unit fiyat seçildi
        PreferredSupplierHadNoCurrentPrice = 3, // Tercih edilen tedarikçinin güncel fiyatı yok, en düşük fiyata düşüldü
        NoSupplierPriceFound = 4             // Hiçbir tedarikçide geçerli fiyat yok
    }

    /// <summary>
    /// Envanter sayımı oturum yaşam döngüsünü belirtir.
    /// Taslak, Sayımda, Onaylandı ve İptal durumları vardır.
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
