namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// Mutfağa gönderilmiş satırı olmayan bir siparişte WasteReason boş bırakılabilir
    /// (bkz. Order.Cancel - yalnızca fired satır varsa zorunlu).
    /// </summary>
    public class CancelOrderDto
    {
        public WasteReason? WasteReason { get; set; }

        public string? WasteReasonNote { get; set; }
    }
}
