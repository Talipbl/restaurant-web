namespace Restaurant.Order
{
    public static class OrderSettings
    {
        public const string GroupName = "Order";

        /// <summary>bkz. REST-221 - açık adisyon listesinde "uzun süre açık" vurgusu için eşik (dakika).</summary>
        public const string LongOpenOrderThresholdMinutes = GroupName + ".LongOpenOrderThresholdMinutes";

        /// <summary>
        /// bkz. REST-226 - masa devir hızı raporunda "aşırı uzun oturum" ayrıştırma eşiği (dakika).
        /// LongOpenOrderThresholdMinutes İLE AYNI KAVRAM DEĞİLDİR - o, HÂLÂ AÇIK bir adisyonun canlı
        /// izlemede ne zaman endişe verici sayılacağını belirler; bu ise KAPANMIŞ bir oturumun
        /// GEÇMİŞE dönük olarak "olağan dışı uzun" sayılıp ortalamadan ayrıştırılacağı eşiktir -
        /// tam bir öğün normal koşullarda 90+ dakika sürebileceğinden daha yüksek bir varsayılan.
        /// </summary>
        public const string LongDineInSessionThresholdMinutes = GroupName + ".LongDineInSessionThresholdMinutes";

        /// <summary>
        /// bkz. REST-294 - sipariş numarası şablonu. Yer tutucular: <c>{Branch}</c>, <c>{Terminal}</c>,
        /// <c>{Date}</c>, <c>{Sequence}</c>. Kod içine gömülmemesinin sebebi, numara biçiminin
        /// işletmeye göre değişen bir tercih olması; şema veya kod değişikliği gerektirmemeli.
        /// </summary>
        public const string OrderNumberFormat = GroupName + ".OrderNumberFormat";
    }
}
