using Restaurant.Devices.Adapters;
using Restaurant.Devices.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Devices.Runtime
{
    /// <summary>
    /// bkz. REST-310 - kayıtlı adaptörleri <c>(DriverKey, Kind)</c> ile indeksler.
    ///
    /// Adaptörler konteynerden <see cref="IDeviceAdapter"/> olarak toplanır; hangi sürücülerin
    /// yüklü olduğu kutu host'unun kararıdır. Bu yüzden "tanınmayan sürücü" normal bir durumdur,
    /// bir programlama hatası değil: cihaz bulut tarafında tanımlanmış ama kutuya o sürücü henüz
    /// dağıtılmamış olabilir.
    /// </summary>
    public class DeviceAdapterResolver : IDeviceAdapterResolver, ITransientDependency
    {
        private readonly IRepository<Device, Guid> _deviceRepository;
        private readonly IEnumerable<IDeviceAdapter> _adapters;

        public DeviceAdapterResolver(
            IRepository<Device, Guid> deviceRepository,
            IEnumerable<IDeviceAdapter> adapters)
        {
            _deviceRepository = deviceRepository;
            _adapters = adapters;
        }

        public async Task<IDeviceAdapter> ResolveAsync(Guid deviceId, CancellationToken cancellationToken = default)
        {
            var device = await _deviceRepository.FindAsync(deviceId, cancellationToken: cancellationToken);

            if (device == null)
            {
                throw new BusinessException(DevicesErrorCodes.DeviceNotFound)
                    .WithData("DeviceId", deviceId);
            }

            var adapter = _adapters.FirstOrDefault(a =>
                string.Equals(a.DriverKey, device.DriverKey, StringComparison.OrdinalIgnoreCase)
                && a.Kind == device.Kind);

            if (adapter == null)
            {
                throw new BusinessException(DevicesErrorCodes.DeviceAdapterNotFound)
                    .WithData("DeviceId", deviceId)
                    .WithData("DriverKey", device.DriverKey)
                    .WithData("Kind", device.Kind.ToString());
            }

            return adapter;
        }
    }
}
