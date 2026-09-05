namespace Restaurant.Order
{
    public static class OrderConsts
    {
        /// <summary>
        /// bkz. REST-294 - şube kodu + terminal kodu + tarih + sıra birleşimi 40'ı zorluyordu;
        /// 64'e çıkarıldı. Mevcut numaralar kısalmadığı için geriye uyumludur.
        /// </summary>
        public const int MaxOrderNumberLength = 64;

        public const int MaxOwnershipTransferReasonLength = 512;

        /// <summary>
        /// bkz. REST-294 - varsayılan sipariş numarası şablonu (bkz. OrderSettings.OrderNumberFormat).
        /// Örnek çıktı: <c>OR-SUBE1-KASA1-20260905-000001</c>.
        /// </summary>
        public const string DefaultOrderNumberFormat = "OR-{Branch}-{Terminal}-{Date}-{Sequence}";

        /// <summary>
        /// Terminal atanmamış (bulut) bağlamda numaraya giren segment. Boş bırakılıp segment
        /// düşürülmüyor: numaranın nerede üretildiği okunabilir kalmalı ve şablon sabit
        /// biçimini korumalı.
        /// </summary>
        public const string CloudTerminalCode = "C";

        /// <summary>Terminal kodunun numaraya giren kısmının üst sınırı.</summary>
        public const int MaxTerminalCodeLength = 8;

        /// <summary>Sıra numarasının sıfır dolgulu genişliği; günde 999.999 siparişe kadar taşmaz.</summary>
        public const int OrderSequenceDigits = 6;
    }

    public static class TableConsts
    {
        public const int MaxNumberLength = 20;

        /// <summary>bkz. REST-226 - masa/bölge karşılaştırması için opsiyonel gruplama etiketi (ör. "Teras", "Salon", "VIP").</summary>
        public const int MaxZoneLength = 100;
    }

    public static class OrderLineConsts
    {
        public const int MaxWasteReasonNoteLength = 500;
    }
}
