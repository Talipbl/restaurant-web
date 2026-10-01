using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Restaurant.Devices.Services;
using Restaurant.Shared.Data;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;

namespace Restaurant.Devices.Runtime
{
    /// <summary>
    /// bkz. REST-310 - kuyruk derinliğini heartbeat'e taşıyan dikiş.
    ///
    /// Kuyruk çalıştırma ile bulut provizyonunun TEK temas noktası budur (REST-281'den ayrılma
    /// gerekçesinin kendisi). Heartbeat'i fiilen GÖNDEREN taraf REST-281'de kalır; burada yalnızca
    /// <c>BranchBoxHeartbeatDto.QueueDepth</c>'e konacak sayı üretilir. Birikme sağlık
    /// göstergesidir: kuyruk derinliği artıyorsa cihaz veya sürücü tarafında bir şey tıkanmıştır.
    /// </summary>
    public interface IQueueDepthProvider
    {
        Task<int> GetQueueDepthAsync();
    }

    /// <summary>
    /// Derinliği kuyruğun kendisinden okur. Kendi kapsamını ve UoW'unu açar: çağıran taraf
    /// (heartbeat göndericisi) bir HTTP isteğinin içinde olmayabilir.
    /// </summary>
    public class DeviceCommandQueueDepthProvider : IQueueDepthProvider, ITransientDependency
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly DeviceWorkerOptions _options;

        public DeviceCommandQueueDepthProvider(
            IServiceScopeFactory scopeFactory,
            IOptions<DeviceWorkerOptions> options)
        {
            _scopeFactory = scopeFactory;
            _options = options.Value;
        }

        public async Task<int> GetQueueDepthAsync()
        {
            using var scope = _scopeFactory.CreateScope();
            var provider = scope.ServiceProvider;

            var currentTenant = provider.GetRequiredService<ICurrentTenant>();
            var currentOu = provider.GetRequiredService<ICurrentOrganizationUnit>();
            var uowManager = provider.GetRequiredService<IUnitOfWorkManager>();
            var queue = provider.GetRequiredService<DeviceCommandQueue>();

            using (currentTenant.Change(_options.TenantId))
            {
                currentOu.Change(_options.OrganizationUnitId);

                using var uow = uowManager.Begin(requiresNew: true);
                var depth = await queue.GetQueueDepthAsync();
                await uow.CompleteAsync();

                return depth;
            }
        }
    }
}
