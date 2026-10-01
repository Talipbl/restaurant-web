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
    /// bkz. REST-326 - kutunun yapılandırma anlık görüntüsünü çektiği uç nokta.
    ///
    /// <para>
    /// Katalog kanalıyla aynı gerekçeyle <b>POST kullanılıyor, GET değil</b>: istek kutunun
    /// kimlik sırrını taşıyor ve sır bir query string'e konursa sunucu erişim loglarına, ters
    /// vekil loglarına ve ara yığınlara düz metin olarak yazılır.
    /// </para>
    ///
    /// <para>
    /// Uç nokta yalnız BULUT host'unda yayınlanır (<c>Restaurant.Sync.HttpApi</c> kutuya
    /// referanslanmaz); yön kutudan buluta doğrudur, kutuda dinlenen bir şey yoktur.
    /// </para>
    /// </summary>
    [RemoteService(Name = SyncRemoteServiceConsts.RemoteServiceName)]
    [Area(SyncRemoteServiceConsts.ModuleName)]
    [Route("api/sync/configuration")]
    public class ConfigurationSyncController : AbpControllerBase
    {
        private readonly IConfigurationSyncAppService _configurationSyncAppService;

        public ConfigurationSyncController(IConfigurationSyncAppService configurationSyncAppService)
        {
            _configurationSyncAppService = configurationSyncAppService;
        }

        /// <summary>
        /// Kutunun uygulaması gereken yapılandırmayı döner. Kimlik doğrulaması gövdedeki kutu
        /// sırrıyla yapılır; kullanıcı oturumu yoktur.
        /// </summary>
        [HttpPost]
        [AllowAnonymous]
        public Task<ConfigurationSnapshotDto> GetConfigurationAsync(
            [FromBody] ConfigurationSyncRequestDto input)
        {
            return _configurationSyncAppService.GetConfigurationAsync(input);
        }
    }
}
