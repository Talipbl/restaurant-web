using Microsoft.Extensions.Options;
using Restaurant.Order.Services;
using Restaurant.Sync.Entities;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Sync.Runtime
{
    /// <summary>
    /// bkz. REST-296 - kutuda siparişe vurulacak katalog sürümü.
    ///
    /// Order modülünün <see cref="NullCatalogVersionProvider"/> varsayılanını DEĞİŞTİRİR:
    /// bulutta "sürüm yok" doğru cevaptır (bulut kataloğun kaynağıdır), kutuda ise elindeki
    /// kopyanın sürümü vardır ve sipariş onunla fiyatlanır.
    /// </summary>
    [Dependency(ReplaceServices = true)]
    [ExposeServices(typeof(ICatalogVersionProvider))]
    public class BranchBoxCatalogVersionProvider : ICatalogVersionProvider, ITransientDependency
    {
        private readonly IRepository<CatalogSyncState, Guid> _stateRepository;
        private readonly CatalogSyncOptions _options;

        public BranchBoxCatalogVersionProvider(
            IRepository<CatalogSyncState, Guid> stateRepository,
            IOptions<CatalogSyncOptions> options)
        {
            _stateRepository = stateRepository;
            _options = options.Value;
        }

        /// <summary>
        /// Hiç senkron olmamış kutuda <c>null</c> döner: damga vurulmaması, YANLIŞ bir damga
        /// vurulmasından iyidir - "hangi sürümle fiyatlandı" sorusunun cevabı gerçekten yoktur.
        /// </summary>
        public async Task<DateTime?> GetCurrentVersionAsync()
        {
            var query = await _stateRepository.GetQueryableAsync();

            return query
                .Where(x => x.OrganizationUnitId == _options.OrganizationUnitId)
                .Select(x => x.LastSyncedVersion)
                .FirstOrDefault();
        }
    }
}
