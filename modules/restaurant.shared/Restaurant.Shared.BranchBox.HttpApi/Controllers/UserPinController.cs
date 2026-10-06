using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Security;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers
{
    /// <summary>
    /// PIN'in şube kutusunda yayınlanan yüzeyi: yalnız DURUM sorgusu. Mutasyon fiilleri
    /// <c>UserPinAdminController</c>'dadır ve yalnız bulut host'unda yayınlanır
    /// (bkz. REST-325).
    ///
    /// <para>
    /// Sınıf artık <c>IUserPinAppService</c>'i uygulamıyor: arayüz yüzeyin tamamını tarif ediyor,
    /// bu controller ise bilinçli olarak onun bir alt kümesini yayınlıyor.
    /// </para>
    /// </summary>
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [Authorize]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
    [Route("api/shared/user-pin")]
    public class UserPinController : AbpControllerBase
    {
        private readonly IUserPinAppService _userPinAppService;

        public UserPinController(IUserPinAppService userPinAppService)
        {
            _userPinAppService = userPinAppService;
        }

        [HttpGet]
        [Route("status")]
        public Task<PinStatusDto> GetStatusAsync()
        {
            return _userPinAppService.GetStatusAsync();
        }

        // PIN MUTASYONU kutuda yayınlanmaz; otorite buluttur. set-initial/change/reset kutuda
        // yazsaydı yeni hash buluta gitmez (bu uçların [SyncCommand]'i yok) ve bir sonraki kimlik
        // snapshot'i onu ezerdi. Fiiller UserPinAdminController'dadır.
        //
        // Kabul edilen bedel: PIN merkezde silinmişse kullanıcı RequirePinSetupMiddleware'den 428
        // alır ve bağlantı dönene kadar kutuda PIN belirleyemez. Kutudan buluta PIN komutu
        // olmadıkça doğru davranış budur; alternatifi iki veritabanında farklı PIN'dir.
    }
}
