using Restaurant.Devices.Adapters;
using Restaurant.Devices.Enums;

namespace Restaurant.Devices.Runtime
{
    /// <summary>
    /// bkz. REST-310 - cihazın verdiği sonucun kuyruktaki karşılığını belirleyen TEK yer.
    ///
    /// Bu tablonun tek bir sınıfta durması bilinçlidir. Kural komut TÜRÜNE bağlıdır ve worker'ın
    /// içine dağılmış <c>if (type == StartPayment)</c> kontrolleri hâlinde yazılırsa, ileride
    /// eklenen bir komut türü sessizce yanlış kovaya düşer — yazdırmada bunun bedeli fazladan bir
    /// fiş, ödemede ikinci bir tahsilattır (bkz. ADR.md → Hata semantiği).
    /// </summary>
    public static class DeviceCommandRetryPolicy
    {
        /// <summary>
        /// | Cihaz sonucu | Print / OpenCashDrawer | StartPayment |
        /// | --- | --- | --- |
        /// | Succeeded | tamamla | tamamla |
        /// | Failed | tekrar dene | doğrudan dead-letter |
        /// | TimedOut | tekrar dene (fazladan fiş katlanılır) | belirsiz - mutabakat |
        /// | Unknown | belirsiz - mutabakat | belirsiz - mutabakat |
        ///
        /// <para>
        /// <b>Failed neden ödemede tekrar denenmez:</b> "kesin başarısızlık" cihazın kendi
        /// raporudur; reddedilen bir kart aynı komutla beş kez denendiğinde hem müşteri hem de
        /// sağlayıcı nezdinde anlamsızdır. Karar kasiyerindir (başka kart, nakit, iptal), bu yüzden
        /// iş doğrudan operatör kuyruğuna düşer.
        /// </para>
        /// </summary>
        public static DeviceCommandDisposition Decide(DeviceCommandType commandType, DeviceOutcome outcome)
        {
            var isPayment = commandType == DeviceCommandType.StartPayment;

            return outcome switch
            {
                DeviceOutcome.Succeeded => DeviceCommandDisposition.Complete,

                DeviceOutcome.Failed => isPayment
                    ? DeviceCommandDisposition.DeadLetterNow
                    : DeviceCommandDisposition.Retry,

                // Timeout, "cevap gelmedi" demektir; komutun çalışıp çalışmadığı bilinmez. Yazıcıda
                // ve çekmecede bu belirsizliğe tekrar denemek katlanılabilir; ödemede katlanılamaz.
                DeviceOutcome.TimedOut => isPayment
                    ? DeviceCommandDisposition.MarkUnknown
                    : DeviceCommandDisposition.Retry,

                // Bağlantı koptu, cevap kayboldu: hiçbir komut türünde otomatik tekrar edilmez.
                DeviceOutcome.Unknown => DeviceCommandDisposition.MarkUnknown,

                _ => DeviceCommandDisposition.MarkUnknown
            };
        }
    }

    /// <summary>Worker'ın bir komut hakkında verebileceği dört karar.</summary>
    public enum DeviceCommandDisposition
    {
        Complete = 1,

        /// <summary>Backoff ile kuyrukta kalır; deneme hakkı tükenirse dead-letter'a düşer.</summary>
        Retry = 2,

        /// <summary>Hak beklemeden doğrudan dead-letter: tekrar denemenin anlamı yok.</summary>
        DeadLetterNow = 3,

        /// <summary>Sonuç belirsiz; otomatik tekrar edilmez, operatör mutabakatına düşer.</summary>
        MarkUnknown = 4
    }
}
