using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.SiteController.Devices
{
    /// <summary>
    /// Termal/mutfak yazıcısı adaptörü. Aldığı şey cihazdan bağımsız bir
    /// <see cref="PrintDocument"/>'tır; ham byte değil.
    ///
    /// Türkçe karakter ve code-page sorunu BU KATMANDA çözülür: belgede metin Unicode'dur,
    /// hangi code-page ile gönderileceği yazıcı modelinin adaptörünün bilgisidir. Bu ayrım
    /// olmasaydı, "ş" harfinin doğru basılması iş katmanının sorunu hâline gelirdi.
    /// </summary>
    public interface IPrinterAdapter : IDeviceAdapter
    {
        /// <summary>
        /// Belgeyi basar. Sonuç kesin değilse (TimedOut/Unknown) çağıran taraf otomatik tekrar
        /// ETMEZ; iş kuyrukta kalır ve operatöre "tekrar yazdır" olarak sunulur. Yazıcıda çift
        /// baskı katlanılabilir ama sessiz olmamalıdır — kasiyer neyin bastığını bilmelidir.
        /// </summary>
        Task<DeviceCommandResult> PrintAsync(PrintDocument document, CancellationToken cancellationToken = default);
    }
}
