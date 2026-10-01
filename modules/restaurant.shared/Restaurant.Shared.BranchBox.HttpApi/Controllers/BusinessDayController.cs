using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Organizations;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers
{
    /// <summary>
    /// Seçili şube için iş günü açma, kapama ve başlangıç saati ayarının OKUNMASI. Ayarın
    /// güncellenmesi <c>BusinessDayAdminController</c>'dadır ve yalnız bulut host'unda
    /// yayınlanır (bkz. REST-325).
    /// </summary>
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
    [Route("api/shared/business-days")]
    public class BusinessDayController : AbpControllerBase
    {
        private readonly IBusinessDayAppService _businessDayAppService;

        public BusinessDayController(IBusinessDayAppService businessDayAppService)
        {
            _businessDayAppService = businessDayAppService;
        }

        /// <summary>O anki açık iş günü, yoksa null.</summary>
        [HttpGet("current")]
        public async Task<BusinessDayDto?> GetCurrentAsync()
        {
            return await _businessDayAppService.GetCurrentAsync();
        }

        /// <summary>Geçmiş iş günü kayıtları, en yeni önce.</summary>
        [HttpGet]
        public async Task<PagedResultDto<BusinessDayDto>> GetListAsync([FromQuery] PagedAndSortedResultRequestDto input)
        {
            return await _businessDayAppService.GetListAsync(input);
        }

        /// <summary>Şubeyi bugünün iş günü için açar.</summary>
        [HttpPost("open")]
        public async Task<BusinessDayDto> OpenAsync()
        {
            return await _businessDayAppService.OpenAsync();
        }

        /// <summary>Açık iş gününü kapatır.</summary>
        [HttpPost("close")]
        public async Task<BusinessDayDto> CloseAsync()
        {
            return await _businessDayAppService.CloseAsync();
        }

        [HttpGet("settings")]
        public async Task<BranchDaySettingsDto> GetSettingsAsync()
        {
            return await _businessDayAppService.GetSettingsAsync();
        }

        // bkz. REST-325 - iş günü AYARININ güncellenmesi kutuda yayınlanmaz. Ayar bulutta
        // yönetilen bir davranış tanımıdır; kutuda yazılsaydı buluta hiç gitmez (bu ucun
        // [SyncCommand]'i yok), üstelik ayarı kutuya indiren sürekli bir kanal da bulunmadığı
        // için (bkz. REST-326) iki taraf kalıcı olarak ayrışırdı. Fiil
        // BusinessDayAdminController'a taşındı; GET burada kalır çünkü kutu gün başlangıç
        // saatini bilmek zorundadır.
    }
}
