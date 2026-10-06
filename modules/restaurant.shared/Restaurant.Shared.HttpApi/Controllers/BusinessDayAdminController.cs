using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Organizations;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers
{
    /// <summary>
    /// İş günü AYARININ (<c>BranchDaySettings</c>) güncellenmesi — yalnız bulut host'unda
    /// yayınlanır. Kutuda yayınlanan okuma ve gün açma/kapama fiilleri
    /// <see cref="BusinessDayController"/>'dadır.
    ///
    /// <para>
    /// Gün açma/kapama ŞUBENİN işlemidir ve kutuda kalır (<c>[SyncCommand]</c> ile buluta replay
    /// edilir); gün başlangıç saati bulutta yönetilir ve kutuya yapılandırma kanalıyla iner.
    /// </para>
    /// </summary>
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
    [Route("api/shared/business-days")]
    public class BusinessDayAdminController : AbpControllerBase
    {
        private readonly IBusinessDayAppService _businessDayAppService;

        public BusinessDayAdminController(IBusinessDayAppService businessDayAppService)
        {
            _businessDayAppService = businessDayAppService;
        }

        [HttpPut("settings")]
        public async Task<BranchDaySettingsDto> UpdateSettingsAsync([FromBody] UpdateBranchDaySettingsDto input)
        {
            return await _businessDayAppService.UpdateSettingsAsync(input);
        }
    }
}
