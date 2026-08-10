using System;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;

namespace Restaurant.Order.Entities
{
    /// <summary>
    /// Order'ın owned koleksiyonu; kendi başına repository'si yok, yaşam döngüsü Order'a bağlı
    /// (bkz. IngredientUnitConversion - aynı desen). Id, DB tarafından üretilir (OwnsMany + ValueGeneratedOnAdd).
    ///
    /// [Owned]: bkz. Payment.cs üstündeki açıklama - Order'da birden fazla owned koleksiyon
    /// (Lines + Payments) olduğunda EF Core'un convention-based keşfi non-deterministik biçimde
    /// bunlardan birini "owned olmayan" sayabiliyor; [Owned] bunu kesin olarak engelliyor.
    /// </summary>
    [Owned]
    public class OrderLine
    {
        public int Id { get; private set; }

        public Guid ProductId { get; private set; }

        public decimal Quantity { get; private set; }

        public decimal UnitPrice { get; private set; }

        /// <summary>
        /// Satış anında ProductOrganizationUnit.Cost'tan donmuş birim maliyet (bkz.
        /// OrderManager.AddLineAsync). Null, "hesaplanmamış/geçersiz" anlamına gelir - 0 ile
        /// karıştırılmamalı (ProductOrganizationUnit.Cost ile aynı gerekçe). İkram/Zayi'de de
        /// korunur - Faz 5 raporlaması için (bkz. REST-99).
        /// </summary>
        public decimal? UnitCost { get; private set; }

        /// <summary>
        /// Quantity * UnitPrice - ancak satır İkram/Zayi/İptal durumundaysa 0 (bkz. REST-99/124:
        /// bu üç durumda ciro 0 sayılır).
        /// </summary>
        public decimal LineTotal { get; private set; }

        /// <summary>Satırın asıl yaşam döngüsü - bkz. OrderLineStatus.</summary>
        public OrderLineStatus Status { get; private set; }

        /// <summary>
        /// Mutfağa gönderilme YA DA (bkz. REST-200/201) mutfak atlanarak doğrudan teslim edilme
        /// damgası. null = henüz ikisi de olmadı. Bu alan "StockConsumedAt" DEĞİLDİR - Order,
        /// stoğun gerçekten düşüp düşmediğini bilmez, yalnızca satırın tüketime/teslime konu
        /// olduğunu bilir (bkz. REST-104/107). İkisi ayrışabilir: reçetesiz bir ürün "uyarı ile
        /// geç" modunda mutfağa gider ama hiç stok hareketi oluşmaz (bkz. REST-136).
        /// FiredAt üç soruyu cevaplar: (1) satır iki kez gönderildi/teslim edildi mi (idempotency),
        /// (2) satır İptal mi yoksa İkram/Zayi mi olmalı (belirleyici "üretildi/teslim edildi mi",
        /// stoğun hareket edip etmediği değil), (3) sınıflandırılacak bir stok hareketi var mı -
        /// bu soru StockTransaction.OrderLineId üzerinden ayrıca sorgulanır (bkz. REST-195).
        /// </summary>
        public DateTime? FiredAt { get; private set; }

        /// <summary>Yalnızca Status=Waste iken dolu (zorunlu) - bkz. REST-111/194.</summary>
        public WasteReason? WasteReason { get; private set; }

        /// <summary>Yalnızca WasteReason=Other iken dolu (zorunlu).</summary>
        public string? WasteReasonNote { get; private set; }

        private OrderLine() { }

        internal OrderLine(Guid productId, decimal quantity, decimal unitPrice, decimal? unitCost = null)
        {
            ProductId = productId;
            SetQuantityCore(quantity);
            SetUnitPriceCore(unitPrice);
            UnitCost = unitCost;
            Status = OrderLineStatus.New;
            RecalculateLineTotal();
        }

        internal void SetQuantity(decimal quantity)
        {
            SetQuantityCore(quantity);
            RecalculateLineTotal();
        }

        internal void SetUnitPrice(decimal unitPrice)
        {
            SetUnitPriceCore(unitPrice);
            RecalculateLineTotal();
        }

        /// <summary>Yeni -> Mutfakta. Damgayı Order atar (bkz. REST-104 sorumluluk dağılımı).</summary>
        internal void MarkFired(DateTime firedAt)
        {
            Status = OrderLineStatus.InKitchen;
            FiredAt = firedAt;
        }

        /// <summary>Mutfakta -> Hazır.</summary>
        internal void MarkReady()
        {
            Status = OrderLineStatus.Ready;
        }

        /// <summary>Hazır -> Teslim.</summary>
        internal void MarkDelivered()
        {
            Status = OrderLineStatus.Delivered;
        }

        /// <summary>
        /// Yeni -> Teslim, mutfak atlanarak (bkz. REST-200/201, Order.DeliverLinesDirectly).
        /// FiredAt yine damgalanır - adının aksine bu alan "mutfağa gönderildi" değil, daha genel
        /// olarak "bu satır için bir stok/tüketim hareketi tetiklendi" anlamına gelir (bkz.
        /// FiredAt'in sınıf üstü XML dokümanındaki üç sorudan (2) ve (3)) - bu damga olmadan
        /// Comp/Waste (EnsureLineFired) bu satırlar için çalışmaz.
        /// </summary>
        internal void MarkDeliveredDirectly(DateTime deliveredAt)
        {
            Status = OrderLineStatus.Delivered;
            FiredAt = deliveredAt;
        }

        /// <summary>Yeni -> İptal (mutfağa gitmeden). Stok hareketi yok.</summary>
        internal void Void()
        {
            Status = OrderLineStatus.Voided;
            RecalculateLineTotal();
        }

        /// <summary>Mutfakta/Hazır/Teslim -> İkram. Stok geri alınmaz, hareket Sale olarak kalır.</summary>
        internal void Comp()
        {
            Status = OrderLineStatus.Comp;
            RecalculateLineTotal();
        }

        /// <summary>
        /// Mutfakta/Hazır/Teslim -> Zayi. Sebep zorunlu; Diğer seçilirse serbest metin de zorunlu
        /// (bkz. REST-111/194).
        /// </summary>
        internal void MarkWaste(WasteReason reason, string? note)
        {
            // İstemci Reason alanını boş bırakırsa (JSON'da eksik/atlanmış) C#'ta non-nullable
            // enum sessizce 0'a (tanımsız bir WasteReason değeri) düşer - "sebep verilmeden işlem
            // reddedilir" kabul kriterini (REST-194) yalnızca Other özel durumu değil, GEÇERSİZ
            // her enum değeri için de zorlamak gerekiyor.
            if (!Enum.IsDefined(typeof(WasteReason), reason))
            {
                throw new BusinessException(OrderErrorCodes.InvalidWasteReason)
                    .WithData("Reason", reason);
            }

            // global:: ile tam nitelenmiş: sınıfta aynı adda bir property (WasteReason) de
            // olduğundan, niteliksiz "WasteReason.Other" derleyicinin property'yi mi yoksa enum
            // tipini mi kastettiğimizi belirsiz bulmasına yol açabilir.
            if (reason == global::Restaurant.Order.WasteReason.Other && string.IsNullOrWhiteSpace(note))
            {
                throw new BusinessException(OrderErrorCodes.WasteReasonNoteRequired);
            }

            WasteReason = reason;
            WasteReasonNote = note;
            Status = OrderLineStatus.Waste;
            RecalculateLineTotal();
        }

        private void SetQuantityCore(decimal quantity)
        {
            if (quantity <= 0)
            {
                throw new BusinessException(OrderErrorCodes.QuantityMustBePositive)
                    .WithData("Quantity", quantity);
            }

            Quantity = quantity;
        }

        private void SetUnitPriceCore(decimal unitPrice)
        {
            if (unitPrice < 0)
            {
                throw new BusinessException(OrderErrorCodes.UnitPriceCannotBeNegative)
                    .WithData("UnitPrice", unitPrice);
            }

            UnitPrice = unitPrice;
        }

        private void RecalculateLineTotal()
        {
            LineTotal = Status is OrderLineStatus.Voided or OrderLineStatus.Comp or OrderLineStatus.Waste
                ? 0
                : Quantity * UnitPrice;
        }
    }
}
