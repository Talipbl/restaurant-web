using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.SiteController.Devices
{
    /// <summary>
    /// Para çekmecesi adaptörü. Çekmece pratikte ayrı bir cihaz değildir: yazıcının çekmece
    /// portundan darbe alarak açılır. Yine de AYRI bir sözleşme olarak durur, çünkü açılma
    /// yetkilendirmesi ve denetim kaydı yazdırmadan bağımsız kurallara tabidir — manuel açılışlar
    /// kullanıcı ve gerekçeyle loglanmak zorundadır (bkz. ADR.md, REST-287).
    /// </summary>
    public interface ICashDrawerAdapter : IDeviceAdapter
    {
        /// <summary>
        /// Çekmeceyi açar. Adaptör yetki kontrolü YAPMAZ — o üst katmanın işidir; adaptöre
        /// gelen komut zaten yetkilendirilmiş sayılır.
        /// </summary>
        Task<DeviceCommandResult> OpenAsync(CancellationToken cancellationToken = default);
    }
}
