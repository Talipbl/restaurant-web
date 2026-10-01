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

            /// <summary>bkz. REST-200/201: mutfak gerektirmeyen ürünleri doğrudan Teslim'e geçirme (New -&gt; Delivered, InKitchen/Ready atlanır).</summary>
            public const string DeliverDirectly = Default + ".DeliverDirectly";
            public const string Void = Default + ".Void";
            public const string Comp = Default + ".Comp";
            public const string Waste = Default + ".Waste";
            public const string TakePayment = Default + ".TakePayment";

            /// <summary>bkz. REST-204 - sipariş toplamına indirim uygulama (satırlara pro-rata dağıtılır).</summary>
            public const string ApplyDiscount = Default + ".ApplyDiscount";

            /// <summary>REST-295 - sipariş yazma sahipliğini açık ve audit'li biçimde devretme.</summary>
            public const string TransferOwnership = Default + ".TransferOwnership";

            /// <summary>bkz. REST-185 - indirimin kâr marjına etkisini (net fiyat üzerinden) raporlama.</summary>
            public const string ViewDiscountMarginReport = Default + ".ViewDiscountMarginReport";

            /// <summary>bkz. REST-221 - adisyon listesi/detayı/açık adisyon listesi ve dışa aktarım (denetim raporu).</summary>
            public const string ViewOrderReport = Default + ".ViewOrderReport";

            /// <summary>bkz. REST-228 - kampanya bazında kullanım/indirim/marj kırılımı (ViewDiscountMarginReport'un TOPLAM görünümünden farklı, kampanya bazlı).</summary>
            public const string ViewCampaignUsageReport = Default + ".ViewCampaignUsageReport";

            /// <summary>bkz. REST-225 - İptal/İkram/Zayi denetim raporu (personel davranışı, hassas - kendi izni).</summary>
            public const string ViewVoidCompWasteReport = Default + ".ViewVoidCompWasteReport";

            /// <summary>bkz. REST-226 - masa devir hızı/doluluk raporu.</summary>
            public const string ViewTableTurnoverReport = Default + ".ViewTableTurnoverReport";

            /// <summary>bkz. REST-227 - bahşiş ölçüm/raporlama (dağıtım/havuz hesabı KAPSAM DIŞI).</summary>
            public const string ViewTipReport = Default + ".ViewTipReport";

            /// <summary>bkz. REST-223 - garson performans raporu (kimlik Order.CreatorId yaklaşıklığı - hassas, kendi izni).</summary>
            public const string ViewStaffPerformanceReport = Default + ".ViewStaffPerformanceReport";

            /// <summary>
            /// Elle stok iadesi tetikleme yetkisi (bkz. REST-137). Order modülünde bu yetkiyi
            /// kontrol eden bir uç nokta HENÜZ yok - elle Return kaydı bugün Inventory'nin genel
            /// amaçlı StockTransactionAppService.CreateAsync'i (Type=Return,
            /// InventoryPermissions.StockTransactions.Create ile korunur) üzerinden, sipariş
            /// numarası referans olarak girilerek yapılıyor. Bu izin, Order tarafında BU aksiyona
            /// özel, olay tabanlı (Order→Inventory event) bir uç nokta eklendiğinde kullanılmak
            /// üzere tanımlandı.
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
