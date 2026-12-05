using Volo.Abp.Reflection;

namespace Restaurant.Order
{
    public class OrderPermissions
    {
        public const string GroupName = "Order";

        public static class Orders
        {
            public const string Default = GroupName + ".Orders";
            public const string View = Default + ".View";
            public const string Create = Default + ".Create";
            public const string AddLine = Default + ".AddLine";
            public const string RemoveLine = Default + ".RemoveLine";
            public const string Close = Default + ".Close";
            public const string Cancel = Default + ".Cancel";
            public const string FireToKitchen = Default + ".FireToKitchen";
            public const string MarkReady = Default + ".MarkReady";
            public const string MarkDelivered = Default + ".MarkDelivered";

            /// <summary>Mutfak gerektirmeyen ürünleri doğrudan Teslim'e geçirme (New -&gt; Delivered, InKitchen/Ready atlanır).</summary>
            public const string DeliverDirectly = Default + ".DeliverDirectly";
            public const string Void = Default + ".Void";
            public const string Comp = Default + ".Comp";
            public const string Waste = Default + ".Waste";
            public const string TakePayment = Default + ".TakePayment";

            /// <summary>Sipariş toplamına indirim uygulama (satırlara pro-rata dağıtılır).</summary>
            public const string ApplyDiscount = Default + ".ApplyDiscount";

            /// <summary>Sipariş yazma sahipliğini açık ve audit'li biçimde devretme.</summary>
            public const string TransferOwnership = Default + ".TransferOwnership";

            /// <summary>İndirimin kâr marjına etkisini (net fiyat üzerinden) raporlama.</summary>
            public const string ViewDiscountMarginReport = Default + ".ViewDiscountMarginReport";

            /// <summary>Adisyon listesi/detayı/açık adisyon listesi ve dışa aktarım (denetim raporu).</summary>
            public const string ViewOrderReport = Default + ".ViewOrderReport";

            /// <summary>Kampanya bazında kullanım/indirim/marj kırılımı (ViewDiscountMarginReport'un TOPLAM görünümünden farklı, kampanya bazlı).</summary>
            public const string ViewCampaignUsageReport = Default + ".ViewCampaignUsageReport";

            /// <summary>İptal/İkram/Zayi denetim raporu (personel davranışı, hassas - kendi izni).</summary>
            public const string ViewVoidCompWasteReport = Default + ".ViewVoidCompWasteReport";

            /// <summary>Masa devir hızı/doluluk raporu.</summary>
            public const string ViewTableTurnoverReport = Default + ".ViewTableTurnoverReport";

            /// <summary>Bahşiş ölçüm/raporlama (dağıtım/havuz hesabı KAPSAM DIŞI).</summary>
            public const string ViewTipReport = Default + ".ViewTipReport";

            /// <summary>Garson performans raporu (kimlik Order.CreatorId yaklaşıklığı - hassas, kendi izni).</summary>
            public const string ViewStaffPerformanceReport = Default + ".ViewStaffPerformanceReport";

            /// <summary>
            /// Elle stok iadesi tetikleme yetkisi. Order modülünde bu yetkiyi kontrol eden uç nokta
            /// yoktur: elle Return kaydı Inventory'nin StockTransactionAppService.CreateAsync'i
            /// (Type=Return, InventoryPermissions.StockTransactions.Create) ile, sipariş numarası
            /// referans girilerek yapılır. İzin, Order tarafına bu aksiyona özel bir uç eklenirse içindir.
            /// </summary>
            public const string ManualReturn = Default + ".ManualReturn";
        }

        public static class Tables
        {
            public const string Default = GroupName + ".Tables";
            public const string View = Default + ".View";
            public const string Create = Default + ".Create";
            public const string Update = Default + ".Update";
            public const string Delete = Default + ".Delete";
        }

        public static string[] GetAll()
        {
            return ReflectionHelper.GetPublicConstantsRecursively(typeof(OrderPermissions));
        }
    }
}
