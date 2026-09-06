namespace Restaurant.Devices.Enums
{
    /// <summary>bkz. REST-281 - bir şube kutusunun bulut tarafındaki yaşam döngüsü.</summary>
    public enum BranchBoxStatus
    {
        /// <summary>Kayıt açıldı, kutu henüz enrollment token'ıyla kendini tanıtmadı.</summary>
        Pending = 1,

        /// <summary>Provizyonlandı ve buluta bağlanabilir.</summary>
        Active = 2,

        /// <summary>
        /// Kimliği iptal edildi; buluta bağlanamaz. Kutu tarafındaki karşılığı: açık vardiyayı
        /// tamamlar, vardiya kapandıktan sonra yeniden açılmaz (bkz. ADR.md → revoke).
        /// </summary>
        Revoked = 3
    }

    /// <summary>BranchBox saat otoritesinin buluta bildirdiği sağlık durumu.</summary>
    public enum BranchBoxClockStatus
    {
        Unsynchronized = 0,
        Healthy = 1,
        Warning = 2
    }

    /// <summary>
    /// bkz. REST-281 - kutuya bağlı cihaz türü. Kutu tarafındaki adaptör sözleşmeleri
    /// (<c>IPrinterAdapter</c>, <c>ICashDrawerAdapter</c>, <c>IPaymentTerminalAdapter</c>) bu
    /// türle eşleşir; tür bulut kaydında da tutulur ki sağlık görünümü cihazı tanıyabilsin.
    /// </summary>
    public enum DeviceKind
    {
        Printer = 1,

        CashDrawer = 2,

        PaymentTerminal = 3,

        BarcodeScanner = 4
    }
}
