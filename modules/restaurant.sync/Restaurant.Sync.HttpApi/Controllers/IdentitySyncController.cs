using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Services;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Auditing;

namespace Restaurant.Sync.Controllers
{
    /// <summary>
    /// bkz. REST-297 - kutunun kimlik anlık görüntüsünü çektiği uç nokta.
    ///
    /// Katalogla aynı gerekçeyle POST: istek kutunun kimlik sırrını taşıyor ve sır query
    /// string'e konursa erişim loglarına, ters vekil loglarına ve tarayıcı geçmişine düz metin
    /// yazılır. Yanıt PIN hash'i taşıdığı için denetim kaydı da kapalıdır.
    /// </summary>
    [RemoteService(Name = SyncRemoteServiceConsts.RemoteServiceName)]
    [Area(SyncRemoteServiceConsts.ModuleName)]
    [Route("api/sync/identity")]
    public class IdentitySyncController : AbpControllerBase
    {
        private readonly IIdentitySyncAppService _identitySyncAppService;

        public IdentitySyncController(IIdentitySyncAppService identitySyncAppService)
        {
            _identitySyncAppService = identitySyncAppService;
        }

        /// <summary>
        /// Kutunun şubesinde giriş yapabilecek kullanıcıları, rolleri ve izinleri döner. Kimlik
        /// doğrulaması gövdedeki kutu sırrıyla yapılır; kullanıcı oturumu yoktur.
        /// </summary>
        [HttpPost]
        [AllowAnonymous]
        [DisableAuditing]
        public Task<IdentitySnapshotDto> GetIdentityAsync([FromBody] IdentitySyncRequestDto input)
        {
            return _identitySyncAppService.GetIdentityAsync(input);
        }
    }
}
