using System;

namespace Restaurant.Order.Etos
{
    /// <summary>
    /// Bir sipariş satırı İkram veya Zayi olarak işaretlendiğinde yayınlanır.
    /// İptal (Void - mutfağa hiç gitmemiş satır) için YAYINLANMAZ, çünkü o durumda hiç stok
    /// hareketi olmamıştır - Inventory'nin tepki vermesi gereken bir şey yoktur.
    /// Type=Comp iken Inventory tarafında no-op (stok geri alınmaz); Type=Waste
    /// iken ilgili Sale hareketi ters kayıt çiftiyle nötralize edilir.
    /// </summary>
    public class OrderLineVoidedEto
    {
        public Guid OrderId { get; set; }

        public string OrderNumber { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public int OrderLineId { get; set; }

        /// <summary>Satırın kutu ile bulutta aynı olan anahtarı; stok hareketi satırı bu anahtarla gösterir.</summary>
        public Guid OrderLineKey { get; set; }

        /// <summary>Yalnızca Comp veya Waste olabilir.</summary>
        public OrderLineStatus Type { get; set; }

        /// <summary>Yalnızca Type=Waste iken dolu.</summary>
        public WasteReason? WasteReason { get; set; }

        public OrderLineVoidedEto()
        {
            OrderNumber = string.Empty;
        }
    }
}
