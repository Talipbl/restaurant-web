using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Services;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Sync.Controllers
{
    /// <summary>
    /// bkz. REST-296 - kutunun katalog anlık görüntüsünü çektiği uç nokta.
    ///
    /// <b>POST kullanılıyor, GET değil.</b> Story "GET /api/sync/catalog?since=" diyordu ama
    /// istek kutunun kimlik sırrını taşıyor; sır bir query string'e konursa sunucu erişim
    /// loglarına, ters vekil loglarına ve tarayıcı geçmişine düz metin olarak yazılır. Sır
    /// gövdede taşınmalı.
    /// </summary>
    [RemoteService(Name = SyncRemoteServiceConsts.RemoteServiceName)]
    [Area(SyncRemoteServiceConsts.ModuleName)]
    [Route("api/sync/catalog")]
    public class CatalogSyncController : AbpControllerBase
    {
        private readonly ICatalogSyncAppService _catalogSyncAppService;

        public CatalogSyncController(ICatalogSyncAppService catalogSyncAppService)
        {
            _catalogSyncAppService = catalogSyncAppService;
        }

        /// <summary>
        /// Kutunun elindeki sürümden sonra değişen katalog kayıtlarını döner. Kimlik doğrulaması
        /// gövdedeki kutu sırrıyla yapılır; kullanıcı oturumu yoktur.
        /// </summary>
        [HttpPost]
        [AllowAnonymous]
        public Task<CatalogSnapshotDto> GetCatalogAsync([FromBody] CatalogSyncRequestDto input)
        {
            return _catalogSyncAppService.GetCatalogAsync(input);
        }
    }
}
