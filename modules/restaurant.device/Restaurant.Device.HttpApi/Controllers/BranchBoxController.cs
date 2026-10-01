using Microsoft.AspNetCore.Mvc;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Auditing;

namespace Restaurant.Devices.Controllers
{
    /// <summary>
    /// bkz. REST-281, REST-322 - şube kutusunun <b>kiracı</b> uçları. ABP'nin conventional
    /// auto-routing'i bu projede kapalı olduğu için controller el ile yazılır.
    ///
    /// Rota iki gruba ayrılır ve bu ayrım kasıtlıdır: <c>api/devices/branch-boxes</c> kiracının
    /// çağırdığı görüntüleme uçlarıdır; <c>/enroll</c> ve <c>/heartbeat</c> ise sahadaki kutunun
    /// çağırdığı, kullanıcı oturumu olmayan uçlardır. Kutu tarafındaki API beyaz listesi de bu
    /// ayrımı görebilmelidir.
    ///
    /// <para>
    /// Host yönetimi <see cref="HostBranchBoxController"/>'dadır ve AYRI bir önektedir
    /// (<c>api/host/devices/...</c>) — böylece kutunun beyaz listesine kazara girmesi
    /// önek düzeyinde imkânsız olur (bkz. REST-322 kabul kriteri 9).
    /// </para>
    /// </summary>
    [Area(DevicesRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = DevicesRemoteServiceConsts.RemoteServiceName)]
    [Route("api/devices/branch-boxes")]
    public class BranchBoxController : AbpControllerBase
    {
        private readonly IBranchBoxAppService _branchBoxAppService;

        public BranchBoxController(IBranchBoxAppService branchBoxAppService)
        {
            _branchBoxAppService = branchBoxAppService;
        }

        /// <summary>Kiracının şube kutuları ve son bilinen sağlıkları.</summary>
        [HttpGet]
        public Task<List<BranchBoxDto>> GetListAsync()
        {
            return _branchBoxAppService.GetListAsync();
        }

        [HttpGet("{id}")]
        public Task<BranchBoxDto> GetAsync(Guid id)
        {
            return _branchBoxAppService.GetAsync(id);
        }

        /* ========================================
         * KUTUNUN ÇAĞIRDIĞI UÇ NOKTALAR
         * ======================================== */

        /// <summary>Kutu, provizyon token'ıyla kalıcı kimlik sırrını alır. Kullanıcı oturumu gerektirmez.</summary>
        [HttpPost("enroll")]
        [DisableAuditing]
        public Task<EnrollBranchBoxResultDto> EnrollAsync([FromBody] EnrollBranchBoxDto input)
        {
            return _branchBoxAppService.EnrollAsync(input);
        }

        /// <summary>
        /// Kutunun sağlık bildirimi. Reddedilen heartbeat HTTP hatası DEĞİL, <c>Accepted=false</c>
        /// olarak döner — kutu "ulaşamıyorum" ile "tanınmıyorum" durumlarını ayırt edebilmelidir.
        /// </summary>
        [HttpPost("heartbeat")]
        [DisableAuditing]
        // bkz. REST-330 - v2 gövdenin sert sınırı. Kutu sınıra kendi tarafında uyar
        // (BranchBoxHeartbeatPayloadGuard); sınır hatalı/kötü niyetli bir istemcinin kanal
        // listesiyle bulutu şişirmesini engeller.
        [RequestSizeLimit(BranchBoxChannelHealthConsts.MaxHeartbeatPayloadBytes)]
        public Task<BranchBoxHeartbeatResultDto> HeartbeatAsync([FromBody] BranchBoxHeartbeatDto input)
        {
            return _branchBoxAppService.HeartbeatAsync(input);
        }
    }
}
