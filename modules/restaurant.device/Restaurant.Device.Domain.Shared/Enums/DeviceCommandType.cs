namespace Restaurant.Devices.Enums
{
    /// <summary>
    /// bkz. REST-281 - kuyruktaki komutun türü. Tür, tekrar politikasını belirlediği için
    /// kuyruğun davranışının parçasıdır: yazdırma ve çekmece güvenle tekrarlanabilir (fazladan
    /// bir fiş katlanılır), ödeme tekrarlanamaz (ikinci tahsilat katlanılmaz).
    /// </summary>
    public enum DeviceCommandType
    {
        Print = 1,

        OpenCashDrawer = 2,

        /// <summary>Ödeme başlatma. Belirsiz sonuçta OTOMATİK TEKRAR EDİLMEZ.</summary>
        StartPayment = 3
    }
}
