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
    /// PIN MUTASYONU — yalnız bulut host'unda yayınlanır (bkz. REST-325). Kutuda yayınlanan
    /// durum sorgusu <see cref="UserPinController"/>'dadır.
    ///
    /// <para>
    /// Buradaki "Admin" bir yetki seviyesi değil, YÜZEY işaretidir: fiiller kullanıcının kendi
    /// PIN'i üzerinde çalışır (yetkilendirme <c>IUserPinAppService</c> tarafındadır), ama uç
    /// nokta şube LAN'ında yayınlanmaz. Gerekçe: PIN otoritesi buluttur; kutuda yazılan bir hash
    /// buluta hiç gitmez ve bir sonraki kimlik snapshot'inde ezilirdi.
    /// </para>
    /// </summary>
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [Authorize]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
    [Route("api/shared/user-pin")]
    public class UserPinAdminController : AbpControllerBase
    {
        private readonly IUserPinAppService _userPinAppService;

        public UserPinAdminController(IUserPinAppService userPinAppService)
        {
            _userPinAppService = userPinAppService;
        }

        [HttpPost]
        [Route("set-initial")]
        public Task SetInitialPinAsync(SetInitialPinDto input)
        {
            return _userPinAppService.SetInitialPinAsync(input);
        }

        [HttpPost]
        [Route("change")]
        public Task ChangePinAsync(ChangePinDto input)
        {
            return _userPinAppService.ChangePinAsync(input);
        }

        [HttpPost]
        [Route("reset")]
        public Task ResetPinAsync(SetInitialPinDto input)
        {
            return _userPinAppService.ResetPinAsync(input);
        }
    }
}
