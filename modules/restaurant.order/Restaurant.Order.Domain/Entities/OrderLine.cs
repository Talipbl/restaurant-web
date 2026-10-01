using System;
using System.Collections.Generic;
using System.Linq;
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

        /// <summary>bkz. REST-203 - Product'ın DEĞİL, satılan gerçek ProductVariant'ın id'si (Product artık şemsiye katalog, fiyat/stok varyant seviyesinde).</summary>
        public Guid ProductVariantId { get; private set; }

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
        /// bkz. REST-204 - sipariş toplamına uygulanan indirimden bu satıra pro-rata düşen pay
        /// (bkz. Order.ApplyDiscount). İkram/Zayi/İptal durumuna geçtikten SONRA bile SIFIRLANMAZ -
        /// "ne kadar indirim verdik" ile "ne kadar ikram ettik" Faz 5'te ayrı sorulabilir sorulardır.
        /// </summary>
        public decimal DiscountAmount { get; private set; }

        /// <summary>
        /// bkz. REST-185 - bu satıra o an uygulanmış kampanyanın Id'si (varsa). Manuel indirim
        /// (Order.ApplyDiscount) tek-parametreli SetDiscount(decimal) overload'unu çağırdığında
        /// null'a döner - "kampanya kaynaklı değil" anlamına gelir. DiscountAmount GİBİ, terminal
        /// duruma geçtikten SONRA da KORUNUR.
        /// </summary>
        public Guid? CampaignId { get; private set; }

        /// <summary>
        /// bkz. REST-183 - seçili modifier opsiyonlarının (adet başına) ExtraCharge toplamı, satır
        /// eklenirken DONDURULMUŞ (bkz. OrderManager.AddLineAsync/ResolveModifierSelectionsAsync).
        /// UnitPrice'a EKLENMEZ - ayrı bir alan olarak tutulur (fiyat/modifier ayrımı denetlenebilir
        /// kalsın diye), ancak LineTotal hesabına adet başına yansır (bkz. RecalculateLineTotal).
        /// </summary>
        public decimal ModifierChargeAmount { get; private set; }

        public List<OrderLineModifierSelection> SelectedModifiers { get; private set; }

        /// <summary>
        /// (Quantity * (UnitPrice + ModifierChargeAmount)) - DiscountAmount - ancak satır İkram/Zayi/İptal durumundaysa 0
        /// (bkz. REST-99/124: bu üç durumda ciro 0 sayılır). UnitPrice HER ZAMAN brüt (KDV dahil)
        /// olduğundan, LineTotal da brüttür - REST-181'de bu ayrıca doğrulandı.
        /// </summary>
        public decimal LineTotal { get; private set; }

        /// <summary>
        /// bkz. REST-181 - satır oluşturulduğunda Product.TaxRate (veya kategori/ayar zincirinden
        /// çözümlenen) oranından donmuş KDV yüzdesi - UnitCost ile AYNI "sonradan değişmez"
        /// gerekçesi (REST-99): oran sonradan değişirse geçmiş siparişlerin KDV'si geriye dönük
        /// değişmemeli.
        /// </summary>
        public decimal TaxRate { get; private set; }

        /// <summary>
        /// bkz. REST-181 - LineTotal'ın (yani indirim/terminal-durum sonrası GERÇEK brüt tutarın)
        /// İÇİNDEN AYRIŞTIRILAN KDV payı - LineTotal/TotalAmount BRÜT kalmaya devam eder, bu alan
        /// yalnızca bilgi amaçlı ayrıştırma. LineTotal 0 ise TaxAmount da otomatik 0 olur (ayrı bir
        /// dallanma gerekmiyor).
        /// </summary>
        public decimal TaxAmount { get; private set; }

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

        /// <summary>
        /// KDS'de fiilen hazırlamaya başlanma damgası. FiredAt, satırın mutfağa gönderildiği
        /// zamanı; bu alan ise mutfak personelinin işi üstlendiği zamanı temsil eder.
        /// </summary>
        public DateTime? PreparationStartedAt { get; private set; }

        /// <summary>
        /// bkz. REST-229 - Mutfakta -> Hazır geçiş damgası. FiredAt'in AKSİNE (REST-200/201'de
        /// "mutfağa gönderildi YA DA doğrudan teslim edildi" ikili anlamı YÜKLENMİŞTİ) bu alan
        /// YALNIZCA gerçek "Hazır" geçişini temsil eder - MarkDeliveredDirectly (mutfak atlanan
        /// yol) bunu HİÇ doldurmaz, null kalır. Damgalar eklenmeden ÖNCEKİ satırlarda (geçmiş veri)
        /// da null'dır - rapor bu satırları SESSİZCE dışlar, uydurma bir süre üretmez.
        /// </summary>
        public DateTime? ReadyAt { get; private set; }

        /// <summary>
        /// bkz. REST-229 - Hazır -> Teslim (normal yol) VEYA Yeni -> Teslim (MarkDeliveredDirectly,
        /// mutfak atlanan yol) geçiş damgası - HER İKİ yolda da doldurulur, bu yüzden "ne zaman
        /// teslim edildi" sorusu FiredAt'in AKSİNE hangi yoldan geldiğinden BAĞIMSIZ tek bir alandan
        /// okunabilir. Mutfak performansı raporu (REST-229) yine de yalnızca ReadyAt DOLU satırları
        /// (gerçekten mutfaktan geçmiş) sayar - doğrudan teslim edilen bir satırın "0 dakika
        /// hazırlık" gibi görünüp ortalamayı yapay şekilde düşürmesini önlemek için.
        /// </summary>
        public DateTime? DeliveredAt { get; private set; }

        /// <summary>Yalnızca Status=Waste iken dolu (zorunlu) - bkz. REST-111/194.</summary>
        public WasteReason? WasteReason { get; private set; }

        /// <summary>Yalnızca WasteReason=Other iken dolu (zorunlu).</summary>
        public string? WasteReasonNote { get; private set; }

        private OrderLine() { }

        internal OrderLine(
            Guid productVariantId,
            decimal quantity,
            decimal unitPrice,
            decimal taxRate,
            decimal? unitCost = null,
            IEnumerable<OrderLineModifierSelection>? selectedModifiers = null)
        {
            ProductVariantId = productVariantId;
            SetQuantityCore(quantity);
            SetUnitPriceCore(unitPrice);
            SetTaxRateCore(taxRate);
            UnitCost = unitCost;
            // bkz. REST-319 - seçimin satırdaki yeri depolama anahtarının parçası (OrderLineId +
            // Position); sırayı seçimlerin YARATILDIĞI tek yer olan burası atar.
            SelectedModifiers = (selectedModifiers ?? Enumerable.Empty<OrderLineModifierSelection>())
                .Select((selection, index) => selection.AtPosition(index))
                .ToList();
            ModifierChargeAmount = SelectedModifiers.Sum(m => m.ExtraCharge);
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

        /// <summary>
        /// bkz. REST-204 - Order.ApplyDiscount (manuel indirim) tarafından çağrılır, kampanya
        /// atıfını (CampaignId) null'a çeker - manuel indirim bir kampanyadan kaynaklanmaz.
        /// </summary>
        internal void SetDiscount(decimal discountAmount)
        {
            SetDiscount(discountAmount, campaignId: null);
        }

        /// <summary>
        /// bkz. REST-185 - Order.ApplyCampaignDiscounts tarafından çağrılır; campaignId, indirimin
        /// hangi kampanyadan geldiğini işaretler (manuel indirim için null). Doğrudan çağıran kod
        /// bu satırın brüt tutarını (Quantity*UnitPrice+ModifierChargeAmount) aşan bir indirim
        /// atayamaz - iki overload da AYNI doğrulamayı paylaşır.
        /// </summary>
        internal void SetDiscount(decimal discountAmount, Guid? campaignId)
        {
            if (discountAmount < 0)
            {
                throw new BusinessException(OrderErrorCodes.DiscountAmountCannotBeNegative)
                    .WithData("DiscountAmount", discountAmount)
                    .WithData("LineId", Id);
            }

            var grossAmount = Quantity * (UnitPrice + ModifierChargeAmount);
            if (discountAmount > grossAmount)
            {
                throw new BusinessException(OrderErrorCodes.DiscountExceedsLineAmount)
                    .WithData("DiscountAmount", discountAmount)
                    .WithData("LineAmount", grossAmount)
                    .WithData("LineId", Id);
            }

            DiscountAmount = discountAmount;
            CampaignId = campaignId;
            RecalculateLineTotal();
        }

        /// <summary>Yeni -> Mutfakta. Damgayı Order atar (bkz. REST-104 sorumluluk dağılımı).</summary>
        internal void MarkFired(DateTime firedAt)
        {
            Status = OrderLineStatus.InKitchen;
            FiredAt = firedAt;
        }

        /// <summary>Mutfaktaki satır için hazırlama başlangıcını bir kez damgalar.</summary>
        internal void MarkPreparationStarted(DateTime preparationStartedAt)
        {
            PreparationStartedAt ??= preparationStartedAt;
        }

        /// <summary>bkz. REST-229 - Mutfakta -> Hazır, ReadyAt damgalanır.</summary>
        internal void MarkReady(DateTime readyAt)
        {
            Status = OrderLineStatus.Ready;
            ReadyAt = readyAt;
        }

        /// <summary>bkz. REST-229 - Hazır -> Teslim, DeliveredAt damgalanır.</summary>
        internal void MarkDelivered(DateTime deliveredAt)
        {
            Status = OrderLineStatus.Delivered;
            DeliveredAt = deliveredAt;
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

            // bkz. REST-229 - bu yol da Teslim'e gider, DeliveredAt yine damgalanır (ReadyAt İSE
            // BİLEREK boş kalır - mutfaktan hiç geçmedi, bkz. ReadyAt sınıf üstü açıklaması).
            DeliveredAt = deliveredAt;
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

        private void SetTaxRateCore(decimal taxRate)
        {
            if (taxRate < 0 || taxRate > 100)
            {
                throw new BusinessException(OrderErrorCodes.TaxRateOutOfRange)
                    .WithData("TaxRate", taxRate);
            }

            TaxRate = taxRate;
        }

        private void RecalculateLineTotal()
        {
            // bkz. REST-204 - Max(0, ...): bir satırın miktarı/fiyatı DiscountAmount atandıktan
            // SONRA düşürülürse (UpdateLineQuantity/UpdateLineUnitPrice) LineTotal negatife
            // düşmesin - DiscountAmount o durumda BİLEREK yeniden dağıtılmaz, ciro asla eksi olamaz.
            LineTotal = Status is OrderLineStatus.Voided or OrderLineStatus.Comp or OrderLineStatus.Waste
                ? 0
                : Math.Max(0, (Quantity * (UnitPrice + ModifierChargeAmount)) - DiscountAmount);

            // bkz. REST-181 - LineTotal (brüt) İÇİNDEKİ KDV payı: TaxAmount = LineTotal * TaxRate / (100 + TaxRate).
            TaxAmount = Math.Round(LineTotal * TaxRate / (100 + TaxRate), 2, MidpointRounding.AwayFromZero);
        }
    }
}
