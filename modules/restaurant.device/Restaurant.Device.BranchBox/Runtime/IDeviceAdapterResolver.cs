using Restaurant.Devices.Adapters;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Devices.Runtime
{
    /// <summary>
    /// bkz. REST-310 - komutun hedeflediği cihazı, onu sürebilecek adaptöre bağlar.
    ///
    /// Eşleme anahtarı <c>(DriverKey, Kind)</c> ikilisidir, tek başına <c>DriverKey</c> değil:
    /// tek bir sürücü birden çok cihaz türünü sürebilir (simülatör tam olarak bunu yapar, üç
    /// adaptörü de "simulator" anahtarını taşır) ve yazıcının çekmece portu üzerinden çekmece
    /// açması gerçek donanımda da aynı durumu üretir.
    /// </summary>
    public interface IDeviceAdapterResolver
    {
        /// <summary>
        /// Cihazı ve adaptörünü çözer. Cihaz bulunamazsa veya sürücüsü için kayıtlı adaptör yoksa
        /// <see cref="Volo.Abp.BusinessException"/> atar — komut SESSİZCE DÜŞÜRÜLMEZ; worker bu
        /// hatayı yakalayıp işi dead-letter'a alır ve operatöre görünür kılar.
        /// </summary>
        Task<IDeviceAdapter> ResolveAsync(Guid deviceId, CancellationToken cancellationToken = default);
    }
}
