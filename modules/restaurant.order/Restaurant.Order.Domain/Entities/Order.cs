using Restaurant.Shared.Enums;
using Restaurant.Shared.Authority;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Order.Entities
{
    /// <summary>
    /// Sipariş aggregate root'u. TotalAmount her zaman satırlardan hesaplanır, dışarıdan set
    /// edilemez. Asıl yaşam döngüsü satır bazında (OrderLine.Status) tutulur; Order.Status
    /// (Açık/Kapalı/İptal) satırlardan ve ödeme durumundan TÜRETİLİR - elle set edilemez, yalnızca
    /// Close()/Cancel() (her ikisi de koşulları kendi içinde doğrulayıp Status'u değiştirir)
    /// üzerinden değişir (bkz. REST-98).
    /// </summary>
    public class Order : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit, IBranchOwnedAggregate
    {
        /// <summary>
        /// Satır bazlı geçerli geçişler (bkz. REST-112). New -> Delivered (bkz. REST-200/201):
        /// mutfak gerektirmeyen (StockMode≠Recipe, ör. kola) ürünler için InKitchen/Ready
        /// atlanabilir - hangi ürünlerin bu yola girebileceğinin doğrulanması cross-module
        /// olduğundan burada DEĞİL, OrderAppService.DeliverLinesDirectlyAsync'te yapılır.
        /// </summary>
        private static readonly Dictionary<OrderLineStatus, OrderLineStatus[]> AllowedLineTransitions = new()
        {
            [OrderLineStatus.New] = new[] { OrderLineStatus.InKitchen, OrderLineStatus.Voided, OrderLineStatus.Delivered },
            [OrderLineStatus.InKitchen] = new[] { OrderLineStatus.Ready, OrderLineStatus.Comp, OrderLineStatus.Waste },
            [OrderLineStatus.Ready] = new[] { OrderLineStatus.Delivered, OrderLineStatus.Comp, OrderLineStatus.Waste },
            [OrderLineStatus.Delivered] = new[] { OrderLineStatus.Comp, OrderLineStatus.Waste },
            [OrderLineStatus.Voided] = Array.Empty<OrderLineStatus>(),
            [OrderLineStatus.Comp] = Array.Empty<OrderLineStatus>(),
            [OrderLineStatus.Waste] = Array.Empty<OrderLineStatus>()
        };

        private static readonly OrderLineStatus[] TerminalLineStatuses =
        {
            OrderLineStatus.Delivered, OrderLineStatus.Voided, OrderLineStatus.Comp, OrderLineStatus.Waste
        };

        public string OrderNumber { get; private set; }

        /// <summary>
        /// bkz. REST-294 - siparişi açan satış terminali. Bulutta <c>null</c>'dır (sipariş bir
        /// terminale bağlı değildir); şube kutusunda zorunludur, çünkü sipariş numarası sayacı
        /// terminal başına tutulur.
        ///
        /// Yabancı anahtar DEĞİLDİR: terminal kavramı `restaurant.device` modülünde yaşar ve
        /// Order modülü onu tanımaz (bağımlılık yönü `device → shared`, `order → shared`).
        /// Terminal silinse bile geçmiş siparişin hangi terminalde açıldığı bilgisi korunur.
        /// </summary>
        public Guid? TerminalId { get; private set; }

        /// <summary>
        /// Siparişin tek yazarlı otoritesi. <c>null</c> bulut sahipliğini, bir değer ise ilgili
        /// OrganizationUnit şubesinin sahipliğini ifade eder. BranchBox.Id ile karıştırılmamalıdır.
        /// </summary>
        public Guid? OwnerOrganizationUnitId { get; private set; }

        public DateTime? OwnershipAcquiredAt { get; private set; }

        /// <summary>
        /// Her sahiplik değişiminde artan fencing değeri. Gecikmiş replay komutları bu sürümü
        /// taşıyarak eski sahibin yazılarının uygulanmasını engeller.
        /// </summary>
        public long OwnershipVersion { get; private set; }

        /// <summary>
        /// bkz. REST-296 - siparişin hangi katalog sürümüyle fiyatlandığı. Yalnızca şube
        /// kutusunda dolar; bulutta açılan siparişte <c>null</c>'dır çünkü bulut zaten kataloğun
        /// kaynağıdır ve "hangi kopyayı kullandım" sorusu orada anlamsızdır.
        ///
        /// Damga sipariş AÇILIRKEN vurulur ve sonradan değişmez: kutu bu sırada elindeki
        /// kataloğa göre fiyatlıyor demektir. Senkron sonrasında merkezdeki fiyat farklıysa,
        /// hangi siparişin hangi sürümle işlendiği ancak bu alan sayesinde bilinebilir - aksi
        /// hâlde fark sessizce ezilirdi (fark raporlaması REST-277'nin işi).
        /// </summary>
        public DateTime? CatalogVersion { get; private set; }

        public decimal TotalAmount { get; private set; }

        /// <summary>bkz. REST-181 - Lines.Sum(TaxAmount); LineTotal/TotalAmount BRÜT kalmaya devam eder, bu yalnızca içindeki KDV payının toplamı.</summary>
        public decimal TotalTaxAmount { get; private set; }

        public OrderStatus Status { get; private set; }

        /// <summary>
        /// bkz. REST-221 - Close()/Cancel() anında damgalanır. BusinessDay/CashSession'daki (REST-215/
        /// 216) AYNI desen: denetim amaçlı bir zaman damgası, AuditedEntity'nin LastModificationTime'ı
        /// gibi DOLAYLI/tesadüfi bir alana DEĞİL, açıkça bu amaç için ayrılmış bir alana yazılır -
        /// ileride kapalı bir siparişe dokunan bir düzeltme akışı eklenirse (ör. yönetici notu)
        /// LastModificationTime kayması "kapanış saati" anlamını sessizce bozardı.
        /// </summary>
        public DateTime? ClosedAt { get; private set; }

        public ServiceType ServiceType { get; private set; }

        /// <summary>Yalnızca ServiceType=DineIn iken set edilebilir (bkz. SetServiceType).</summary>
        public Guid? TableId { get; private set; }

        /// <summary>
        /// bkz. REST-180 - Order.ServiceType'tan (teslimat biçimi) TAMAMEN bağımsız: hangi SATIŞ
        /// PLATFORMU üzerinden geldiği. Satır fiyatları bu alan üzerinden çözülüp donduğundan
        /// (bkz. OrderManager.AddLineAsync), sipariş oluşturulduktan SONRA DEĞİŞTİRİLEMEZ - kanal,
        /// ServiceType/TableId gibi lojistik bir ayrıntı değil, siparişin KÖKENİdir.
        /// </summary>
        public SalesChannel SalesChannel { get; private set; }

        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public virtual ICollection<OrderLine> Lines { get; private set; }

        public virtual ICollection<Payment> Payments { get; private set; }

        protected Order()
        {
            Lines = new List<OrderLine>();
            Payments = new List<Payment>();
        }

        public Order(
            Guid id,
            Guid organizationUnitId,
            string orderNumber,
            ServiceType serviceType = ServiceType.Takeaway,
            Guid? tableId = null,
            SalesChannel salesChannel = SalesChannel.InStore,
            Guid? terminalId = null
        ) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            TerminalId = terminalId;
            SetOrderNumber(orderNumber);
            SetServiceType(serviceType, tableId);
            SalesChannel = salesChannel;

            Lines = new List<OrderLine>();
            Payments = new List<Payment>();
            TotalAmount = 0;
            TotalTaxAmount = 0;
            Status = OrderStatus.Open;
            OwnershipVersion = 0;
        }

        /// <summary>
        /// bkz. REST-296 - siparişi, açıldığı andaki katalog sürümüyle damgalar. Yalnızca bir kez
        /// yazılır: ikinci kez damgalamak "bu sipariş şu sürümle fiyatlandı" ifadesini geçersiz
        /// kılardı, çünkü fiyatlar zaten hesaplanmış olur.
        /// </summary>
        public void StampCatalogVersion(DateTime? catalogVersion)
        {
            if (CatalogVersion.HasValue)
            {
                throw new BusinessException(OrderErrorCodes.CatalogVersionAlreadyStamped)
                    .WithData("OrderId", Id);
            }

            CatalogVersion = catalogVersion;
        }

        /// <summary>Bulut sahipliğindeki yeni/açık siparişi bir şubeye verir.</summary>
        public void AcquireOwnership(Guid organizationUnitId, DateTime acquiredAt, long expectedVersion)
        {
            if (organizationUnitId == Guid.Empty)
            {
                throw new ArgumentException("Owner organization unit cannot be empty.", nameof(organizationUnitId));
            }

            if (OwnerOrganizationUnitId.HasValue)
            {
                throw new BusinessException(OrderErrorCodes.OrderOwnershipTransferNotAllowed)
                    .WithData("OwnerOrganizationUnitId", OwnerOrganizationUnitId)
                    .WithData("TargetOrganizationUnitId", organizationUnitId);
            }

            ChangeOwnership(organizationUnitId, acquiredAt, expectedVersion);
        }

        /// <summary>
        /// Mevcut sahip tarafından yapılan açık devir. Ağdan kopuk kutuyu merkezden zorla ele
        /// geçirmek bu metodun kapsamı değildir; böyle bir akış tek-yazar garantisini bozar.
        /// </summary>
        public void TransferOwnership(Guid? targetOrganizationUnitId, DateTime transferredAt, long expectedVersion)
        {
            if (targetOrganizationUnitId == Guid.Empty)
            {
                throw new ArgumentException("Target organization unit cannot be empty.", nameof(targetOrganizationUnitId));
            }

            if (OwnerOrganizationUnitId == targetOrganizationUnitId)
            {
                throw new BusinessException(OrderErrorCodes.OrderOwnershipNoOp)
                    .WithData("OwnerOrganizationUnitId", OwnerOrganizationUnitId);
            }

            ChangeOwnership(targetOrganizationUnitId, transferredAt, expectedVersion);
        }

        internal void ReleaseOwnershipAfterSuccessfulSync(
            Guid ownerOrganizationUnitId,
            long expectedVersion,
            DateTime releasedAt)
        {
            if (Status is not (OrderStatus.Closed or OrderStatus.Cancelled))
            {
                throw new BusinessException(OrderErrorCodes.OrderOwnershipReleaseRequiresClosedOrder)
                    .WithData("OrderId", Id)
                    .WithData("Status", Status);
            }

            if (OwnerOrganizationUnitId != ownerOrganizationUnitId)
            {
                throw new BusinessException(OrderErrorCodes.OrderWriteAuthorityMismatch)
                    .WithData("OrderId", Id)
                    .WithData("OwnerOrganizationUnitId", OwnerOrganizationUnitId)
                    .WithData("CurrentOrganizationUnitId", ownerOrganizationUnitId);
            }

            ChangeOwnership(null, releasedAt, expectedVersion);
        }

        private void ChangeOwnership(Guid? targetOrganizationUnitId, DateTime changedAt, long expectedVersion)
        {
            if (expectedVersion != OwnershipVersion)
            {
                throw new BusinessException(OrderErrorCodes.OrderOwnershipVersionMismatch)
                    .WithData("OrderId", Id)
                    .WithData("ExpectedOwnershipVersion", expectedVersion)
                    .WithData("ActualOwnershipVersion", OwnershipVersion);
            }

            OwnerOrganizationUnitId = targetOrganizationUnitId;
            OwnershipAcquiredAt = targetOrganizationUnitId.HasValue ? changedAt : null;
            OwnershipVersion++;
        }

        public void SetOrderNumber(string orderNumber)
        {
            OrderNumber = Check.NotNullOrWhiteSpace(orderNumber, nameof(orderNumber), OrderConsts.MaxOrderNumberLength);
        }

        /// <summary>
        /// Salon (DineIn) siparişte masa zorunlu; diğer servis tiplerinde (Takeaway/PickUp)
        /// masa set edilemez. Masa doluluk takibi (Occupy/Release) burada değil, ayrı bir
        /// aggregate olan Table üzerinde, OrderManager tarafından koordine edilir (REST-128).
        /// </summary>
        private void SetServiceType(ServiceType serviceType, Guid? tableId)
        {
            if (serviceType == ServiceType.DineIn)
            {
                if (tableId == null)
                {
                    throw new BusinessException(OrderErrorCodes.TableRequiredForDineIn);
                }
            }
            else if (tableId != null)
            {
                throw new BusinessException(OrderErrorCodes.TableNotAllowedForServiceType)
                    .WithData("ServiceType", serviceType);
            }

            ServiceType = serviceType;
            TableId = tableId;
        }

        /// <summary>
        /// Updates the service context of an open order. Table occupancy is coordinated by
        /// OrderManager because Table is a separate aggregate.
        /// </summary>
        public void UpdateServiceContext(ServiceType serviceType, Guid? tableId)
        {
            EnsureOpen();
            SetServiceType(serviceType, tableId);
        }

        #region Satır ekleme/çıkarma/güncelleme (yalnızca Yeni satırlar)

        public OrderLine AddLine(
            Guid productVariantId,
            decimal quantity,
            decimal unitPrice,
            decimal taxRate,
            decimal? unitCost = null,
            IEnumerable<OrderLineModifierSelection>? selectedModifiers = null)
        {
            EnsureOpen();

            var line = new OrderLine(productVariantId, quantity, unitPrice, taxRate, unitCost, selectedModifiers);
            Lines.Add(line);
            RecalculateTotal();
            return line;
        }

        public void RemoveLine(OrderLine line)
        {
            EnsureOpen();
            EnsureLineInOrder(line);
            EnsureLineIsNew(line);

            if (Lines.Remove(line))
            {
                RecalculateTotal();
            }
        }

        public void UpdateLineQuantity(OrderLine line, decimal quantity)
        {
            EnsureOpen();
            EnsureLineInOrder(line);
            EnsureLineIsNew(line);

            line.SetQuantity(quantity);
            RecalculateTotal();
        }

        public void UpdateLineUnitPrice(OrderLine line, decimal unitPrice)
        {
            EnsureOpen();
            EnsureLineInOrder(line);
            EnsureLineIsNew(line);

            line.SetUnitPrice(unitPrice);
            RecalculateTotal();
        }

        #endregion

        #region Satır yaşam döngüsü (REST-98/192/193/194)

        /// <summary>
        /// Verilen satırları Mutfakta'ya alır ve FiredAt damgalar (bkz. REST-104 sorumluluk
        /// dağılımı - stok düşümü Inventory tarafında, event handler'da yapılır; damgayı Order
        /// kendisi atar). Tümü ya da hiçbiri: herhangi bir satır Yeni durumda değilse hiçbiri
        /// geçmez.
        /// </summary>
        public void FireLines(IReadOnlyCollection<OrderLine> lines, DateTime firedAt)
        {
            EnsureOpen();

            if (lines.Count == 0)
            {
                throw new BusinessException(OrderErrorCodes.NoLinesSelected);
            }

            foreach (var line in lines)
            {
                EnsureLineInOrder(line);
                EnsureLineTransition(line.Status, OrderLineStatus.InKitchen);
            }

            foreach (var line in lines)
            {
                line.MarkFired(firedAt);
            }
        }

        /// <summary>
        /// Mutfaktaki satırların fiili hazırlama başlangıcını kaydeder. Çağrı idempotenttir;
        /// daha önce üstlenilmiş bir satırın ilk başlangıç zamanı korunur.
        /// </summary>
        public void StartPreparingLines(IReadOnlyCollection<OrderLine> lines, DateTime preparationStartedAt)
        {
            EnsureOpen();

            if (lines.Count == 0)
            {
                throw new BusinessException(OrderErrorCodes.NoLinesSelected);
            }

            foreach (var line in lines)
            {
                EnsureLineInOrder(line);
                if (line.Status != OrderLineStatus.InKitchen)
                {
                    throw new BusinessException(OrderErrorCodes.InvalidLineStatusTransition)
                        .WithData("CurrentStatus", line.Status)
                        .WithData("TargetStatus", OrderLineStatus.InKitchen);
                }
            }

            foreach (var line in lines)
            {
                line.MarkPreparationStarted(preparationStartedAt);
            }
        }

        /// <summary>bkz. REST-229 - readyAt İSTEĞE BAĞLI/en sonda (AddPayment/Close'daki AYNI gerekçe - mevcut çağrı yerlerinin değişmeden derlenmesi gerekiyordu). Üretim akışı (OrderManager.MarkLinesReady) HER ZAMAN Clock.Now'ı açıkça geçer.</summary>
        public void MarkLineReady(OrderLine line, DateTime? readyAt = null)
        {
            EnsureOpen();
            EnsureLineInOrder(line);
            EnsureLineTransition(line.Status, OrderLineStatus.Ready);

            line.MarkReady(readyAt ?? DateTime.UtcNow);
        }

        /// <summary>bkz. MarkLineReady - deliveredAt İLE AYNI gerekçe.</summary>
        public void MarkLineDelivered(OrderLine line, DateTime? deliveredAt = null)
        {
            EnsureOpen();
            EnsureLineInOrder(line);
            EnsureLineTransition(line.Status, OrderLineStatus.Delivered);

            line.MarkDelivered(deliveredAt ?? DateTime.UtcNow);
        }

        /// <summary>
        /// Mutfak gerektirmeyen (StockMode≠Recipe) satırları doğrudan Yeni'den Teslim'e geçirir -
        /// InKitchen/Ready adımları atlanır (bkz. REST-200/201: "kolayı mutfağa gönderemem").
        /// Hangi ürünlerin bu yola girebileceğinin doğrulanması cross-module olduğundan (Order,
        /// Product'ın StockMode'unu bilmez) burada DEĞİL, OrderAppService'te yapılır - bu metod
        /// yalnızca yapısal geçiş kuralını (New -> Delivered izinli mi) zorlar. FiredAt yine
        /// damgalanır (bkz. OrderLine.MarkDeliveredDirectly) - Comp/Waste akışının çalışması ve
        /// Cancel'ın bu satırı Zayi'ye çevirmesi için gerekli. Tümü ya da hiçbiri: FireLines ile
        /// aynı desen.
        /// </summary>
        public void DeliverLinesDirectly(IReadOnlyCollection<OrderLine> lines, DateTime deliveredAt)
        {
            EnsureOpen();

            if (lines.Count == 0)
            {
                throw new BusinessException(OrderErrorCodes.NoLinesSelected);
            }

            foreach (var line in lines)
            {
                EnsureLineInOrder(line);
                EnsureLineTransition(line.Status, OrderLineStatus.Delivered);
            }

            foreach (var line in lines)
            {
                line.MarkDeliveredDirectly(deliveredAt);
            }
        }

        /// <summary>Mutfağa gitmemiş (Yeni) satırı iptal eder - stok hareketi yok.</summary>
        public void VoidLine(OrderLine line)
        {
            EnsureOpen();
            EnsureLineInOrder(line);
            EnsureLineIsNew(line);

            line.Void();
            RecalculateTotal();
        }

        /// <summary>Mutfağa gönderilmiş (FiredAt dolu) satırı İkram olarak işaretler.</summary>
        public void CompLine(OrderLine line)
        {
            EnsureOpen();
            EnsureLineInOrder(line);
            EnsureLineFired(line);
            EnsureLineTransition(line.Status, OrderLineStatus.Comp);

            line.Comp();
            RecalculateTotal();
        }

        /// <summary>Mutfağa gönderilmiş satırı Zayi olarak işaretler - sebep zorunlu.</summary>
        public void WasteLine(OrderLine line, WasteReason reason, string? note)
        {
            EnsureOpen();
            EnsureLineInOrder(line);
            EnsureLineFired(line);
            EnsureLineTransition(line.Status, OrderLineStatus.Waste);

            line.MarkWaste(reason, note);
            RecalculateTotal();
        }

        #endregion

        #region Sipariş kapatma/iptal (REST-98/113/124)

        /// <summary>
        /// Yalnızca her iki koşul sağlandığında kapatılabilir: karşılama tamam (tüm satırlar
        /// terminal - Teslim/İptal/İkram/Zayi, hiçbiri Yeni/Mutfakta/Hazır değil ve en az bir
        /// satır var) VE tahsilat tamam (toplam ödeme = TotalAmount).
        /// </summary>
        /// <summary>
        /// bkz. REST-221 - closedAt İSTEĞE BAĞLI/en sonda eklendi (bkz. AddPayment'taki AYNI
        /// gerekçe - mevcut çağrı yerlerinin değişmeden derlenmeye devam etmesi gerekiyordu).
        /// Verilmezse DateTime.UtcNow kullanılır; üretim akışı (OrderManager.CloseOrderAsync)
        /// HER ZAMAN Clock.Now'ı açıkça geçer - varsayılan yalnızca eski/doğrudan-entity testleri içindir.
        /// </summary>
        public void Close(DateTime? closedAt = null)
        {
            EnsureOpen();

            if (!IsFulfillmentComplete())
            {
                throw new BusinessException(OrderErrorCodes.OrderFulfillmentNotComplete);
            }

            EnsureFullyPaid();

            Status = OrderStatus.Closed;
            ClosedAt = closedAt ?? DateTime.UtcNow;
        }

        /// <summary>
        /// Tüm siparişi iptal eder. FiredAt=null (mutfağa gitmemiş) satırlar İptal'e; FiredAt dolu
        /// (yemek yapılmış) satırlar Zayi'ye çevrilir - stok geri gelmez, otomatik Return
        /// YAPILMAZ (bkz. REST-137). Fired satır yoksa wasteReason gerekmez.
        /// </summary>
        /// <summary>bkz. Close - closedAt İLE AYNI gerekçe (İSTEĞE BAĞLI/en sonda, üretimde her zaman Clock.Now).</summary>
        public void Cancel(WasteReason? wasteReason, string? wasteReasonNote, DateTime? closedAt = null)
        {
            EnsureOpen();

            var nonTerminalLines = Lines.Where(l => !TerminalLineStatuses.Contains(l.Status)).ToList();
            var firedLines = nonTerminalLines.Where(l => l.FiredAt != null).ToList();

            if (firedLines.Count > 0 && wasteReason == null)
            {
                throw new BusinessException(OrderErrorCodes.WasteReasonRequired);
            }

            foreach (var line in nonTerminalLines)
            {
                if (line.FiredAt == null)
                {
                    line.Void();
                }
                else
                {
                    line.MarkWaste(wasteReason!.Value, wasteReasonNote);
                }
            }

            RecalculateTotal();
            Status = OrderStatus.Cancelled;
            ClosedAt = closedAt ?? DateTime.UtcNow;
        }

        #endregion

        #region Ödeme

        /// <summary>
        /// Siparişe ödeme kaydeder (kısmi ödeme dahil). Toplam ödeme TotalAmount'ı aşarsa reddedilir
        /// (bahşiş bu kontrole dahil değil - ayrı alan, bkz. Payment.Tip). PaidAt çağıran taraftan
        /// gelir (bkz. sınıf üstü açıklama). receivedByUserId/cashSessionId (bkz. REST-216/217)
        /// SONRADAN eklendi ve BİLEREK opsiyonel/en sonda - mevcut çağrı yerlerinin (ör.
        /// Order_Payment_Tests) değişmeden derlenmeye/geçmeye devam etmesi gerekiyordu (bkz.
        /// REST-217 kabul kriteri "mevcut Order ödeme testleri değişmeden yeşil").
        /// </summary>
        public Payment AddPayment(
            PaymentType paymentType,
            decimal amount,
            decimal tip,
            DateTime paidAt,
            Guid? receivedByUserId = null,
            Guid? cashSessionId = null,
            Guid? paymentId = null)
        {
            EnsureOpen();

            var amountPaidAfter = CalculateAmountPaid() + amount;
            if (amountPaidAfter > TotalAmount)
            {
                throw new BusinessException(OrderErrorCodes.PaymentExceedsOrderTotal)
                    .WithData("TotalAmount", TotalAmount)
                    .WithData("AmountPaid", CalculateAmountPaid())
                    .WithData("Amount", amount);
            }

            var payment = new Payment(paymentId ?? Guid.NewGuid(), Id, paymentType, amount, tip, paidAt, receivedByUserId, cashSessionId);
            Payments.Add(payment);
            return payment;
        }

        public decimal CalculateAmountPaid()
        {
            return Payments.Sum(p => p.Amount);
        }

        #endregion

        #region İndirim (REST-204)

        /// <summary>
        /// Sipariş toplamına uygulanan indirim, TERMİNAL OLMAYAN (İptal/İkram/Zayi DIŞINDAKİ)
        /// satırlara brüt tutarlarıyla (Quantity*UnitPrice) orantılı olarak dağıtılır - Order
        /// üzerinde ayrı bir indirim alanı YOK, TotalAmount her zaman Lines.Sum(LineTotal)
        /// değişmezini korur (bkz. sınıf üstü açıklama). Her çağrı, uygun satırların
        /// DiscountAmount'ını SIFIRDAN yeniden hesaplar (önceki dağıtımın üstüne eklemez) -
        /// idempotent, REST-185 (kampanya motoru) her yeniden hesaplamada bu metodu tekrar
        /// çağırabilir. Terminal satırların ÖNCEDEN atanmış DiscountAmount'ına DOKUNULMAZ (bkz.
        /// OrderLine.DiscountAmount - "ne kadar indirim verdik" ile "ne kadar ikram ettik" ayrı
        /// sorulardır). Yuvarlama artığı (kuruş hassasiyetine yuvarlamadan kaynaklanan fark) en
        /// büyük brüt tutarlı satıra eklenir - küçük tutarlı çok satırlı siparişlerde kuruş
        /// farkının kaybolmaması için.
        /// </summary>
        public void ApplyDiscount(decimal totalDiscountAmount)
        {
            EnsureOpen();
            EnsureNoPaymentReceived();

            if (totalDiscountAmount < 0)
            {
                throw new BusinessException(OrderErrorCodes.DiscountAmountCannotBeNegative)
                    .WithData("DiscountAmount", totalDiscountAmount);
            }

            var eligibleLines = Lines.Where(l => l.Status is not (
                OrderLineStatus.Voided or OrderLineStatus.Comp or OrderLineStatus.Waste)).ToList();

            var grossTotal = eligibleLines.Sum(l => l.Quantity * l.UnitPrice);

            if (totalDiscountAmount > grossTotal)
            {
                throw new BusinessException(OrderErrorCodes.DiscountExceedsOrderTotal)
                    .WithData("DiscountAmount", totalDiscountAmount)
                    .WithData("OrderGrossTotal", grossTotal);
            }

            var shares = DistributeProportionally(eligibleLines, totalDiscountAmount);
            foreach (var line in eligibleLines)
            {
                line.SetDiscount(shares[line]);
            }

            RecalculateTotal();
        }

        /// <summary>
        /// bkz. REST-185 - kampanya motorunun ÖNCEDEN hesapladığı, HER SATIR için ayrı ayrı
        /// (tutar, kampanya) çiftlerini idempotent uygular. Sözlükte OLMAYAN uygun (terminal
        /// olmayan) satırların DiscountAmount'ı SIFIRLANIR (önceki hesaplamada bir kampanya
        /// uygulanabilirken artık uygulanamıyorsa temizlenmeli - ör. satır Comp'a geçti ya da
        /// hiçbir kampanya artık eşleşmiyor). Terminal satırlara (Voided/Comp/Waste) DOKUNULMAZ -
        /// ApplyDiscount İLE AYNI gerekçe (REST-204). ApplyDiscount(decimal) (manuel, REST-204) ile
        /// TAMAMEN BAĞIMSIZ bir yazma yoludur - ikisi de aynı alanı idempotent YENİDEN YAZAR, "son
        /// çağrı kazanır" (bilinçli basitlik tercihi - REST-185 planına bkz). OrderLine.Id (int)
        /// DEĞİL, OrderLine REFERANSI anahtar olarak kullanılır - Id DB tarafından üretildiğinden
        /// (ValueGeneratedOnAdd), henüz kaydedilmemiş birden fazla satır aynı Id'yi (0) paylaşabilir;
        /// referans anahtarlama bu çakışmadan tamamen bağışıktır (VoidLine/CompLine gibi diğer Order
        /// metodlarının zaten OrderLine referansı almasıyla AYNI tutarlılık).
        /// </summary>
        public void ApplyCampaignDiscounts(IReadOnlyDictionary<OrderLine, (decimal Amount, Guid CampaignId)> lineDiscounts)
        {
            EnsureOpen();
            EnsureNoPaymentReceived();

            var eligibleLines = Lines.Where(l => l.Status is not (
                OrderLineStatus.Voided or OrderLineStatus.Comp or OrderLineStatus.Waste)).ToList();

            foreach (var line in eligibleLines)
            {
                if (lineDiscounts.TryGetValue(line, out var winner))
                {
                    line.SetDiscount(winner.Amount, winner.CampaignId);
                }
                else
                {
                    line.SetDiscount(0m, null);
                }
            }

            RecalculateTotal();
        }

        /// <summary>
        /// bkz. REST-204 - toplam bir tutarı, verilen satırlara brüt (Quantity*UnitPrice)
        /// tutarlarıyla orantılı dağıtır, yuvarlama artığını en büyük brüt tutarlı satıra ekler.
        /// ApplyDiscount(decimal) VE REST-185 kampanya motorunun (FixedAmount kampanyaların havuz
        /// dağıtımı için, bkz. OrderManager.RecalculateCampaignDiscountsAsync) ORTAK kullandığı TEK
        /// algoritma - kopyalanmaz. totalAmount &lt;= lines.Sum(gross) OLMALIDIR (çağıran taraf
        /// garanti eder; bu metod kendi başına üst sınır kontrolü YAPMAZ). OrderLine REFERANSI
        /// anahtar olarak kullanılır (bkz. ApplyCampaignDiscounts üstü açıklama - Id çakışması riski YOK).
        /// </summary>
        internal static Dictionary<OrderLine, decimal> DistributeProportionally(IReadOnlyCollection<OrderLine> lines, decimal totalAmount)
        {
            var result = new Dictionary<OrderLine, decimal>();
            var grossTotal = lines.Sum(l => l.Quantity * l.UnitPrice);

            if (grossTotal == 0 || totalAmount == 0)
            {
                foreach (var line in lines)
                {
                    result[line] = 0m;
                }
                return result;
            }

            var allocated = 0m;
            OrderLine? largestLine = null;
            var largestGrossAmount = -1m;

            foreach (var line in lines)
            {
                var grossAmount = line.Quantity * line.UnitPrice;
                var share = Math.Round(totalAmount * grossAmount / grossTotal, 2, MidpointRounding.AwayFromZero);
                result[line] = share;
                allocated += share;

                if (grossAmount > largestGrossAmount)
                {
                    largestGrossAmount = grossAmount;
                    largestLine = line;
                }
            }

            var remainder = totalAmount - allocated;
            if (remainder != 0 && largestLine != null)
            {
                result[largestLine] += remainder;
            }

            return result;
        }

        private void EnsureNoPaymentReceived()
        {
            if (CalculateAmountPaid() > 0)
            {
                throw new BusinessException(OrderErrorCodes.DiscountCannotBeChangedAfterPayment)
                    .WithData("AmountPaid", CalculateAmountPaid());
            }
        }

        #endregion

        #region Yardımcılar

        private bool IsFulfillmentComplete()
        {
            return Lines.Count > 0 && Lines.All(l => TerminalLineStatuses.Contains(l.Status));
        }

        private void EnsureOpen()
        {
            if (Status != OrderStatus.Open)
            {
                throw new BusinessException(OrderErrorCodes.OrderClosedOrCancelled)
                    .WithData("Status", Status);
            }
        }

        private void EnsureLineInOrder(OrderLine line)
        {
            // Aggregate kendi bütünlüğünü çağırana güvenmeden korumalı: line, BAŞKA bir Order'a
            // ait olabilir (ör. yanlışlıkla çapraz-order çağrı) - null kontrolü tek başına bunu
            // yakalamaz.
            if (line == null || !Lines.Contains(line))
            {
                throw new BusinessException(OrderErrorCodes.OrderLineNotFound);
            }
        }

        private static void EnsureLineIsNew(OrderLine line)
        {
            if (line.Status != OrderLineStatus.New)
            {
                throw new BusinessException(OrderErrorCodes.OnlyNewLineCanBeModified)
                    .WithData("LineId", line.Id)
                    .WithData("Status", line.Status);
            }
        }

        private static void EnsureLineFired(OrderLine line)
        {
            if (line.FiredAt == null)
            {
                throw new BusinessException(OrderErrorCodes.LineNotFiredYet)
                    .WithData("LineId", line.Id);
            }
        }

        private static void EnsureLineTransition(OrderLineStatus current, OrderLineStatus target)
        {
            if (!AllowedLineTransitions[current].Contains(target))
            {
                throw new BusinessException(OrderErrorCodes.InvalidLineStatusTransition)
                    .WithData("CurrentStatus", current)
                    .WithData("TargetStatus", target);
            }
        }

        private void EnsureFullyPaid()
        {
            if (CalculateAmountPaid() < TotalAmount)
            {
                throw new BusinessException(OrderErrorCodes.OrderNotFullyPaid)
                    .WithData("TotalAmount", TotalAmount)
                    .WithData("AmountPaid", CalculateAmountPaid());
            }
        }

        private void RecalculateTotal()
        {
            TotalAmount = Lines.Sum(l => l.LineTotal);
            TotalTaxAmount = Lines.Sum(l => l.TaxAmount);
        }

        #endregion
    }
}
