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
    /// Şube güvenlik ayarlarının YÖNETİM yüzeyi; yalnız bulut host'unda yayınlanır
    /// (bkz. REST-325). Okuma <c>BranchSecuritySettingsController</c>'dadır ve kutu dilimindedir:
    /// hareketsizlik kilidi süresini kutunun da okuyabilmesi gerekiyor.
    ///
    /// <para>
    /// Route öneki kasıtlı olarak aynı kaldı — istemci sözleşmesi değişmiyor; ayrılan şey
    /// fiillerin hangi yüzeyde yayınlandığı. Ad eki yetki seviyesi değil, YÜZEY işaretidir.
    /// </para>
    /// </summary>
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [Authorize]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
    [Route("api/shared/branch-security-settings")]
    public class BranchSecuritySettingsAdminController : AbpControllerBase
    {
        private readonly IBranchSecuritySettingsAppService _branchSecuritySettingsAppService;

        public BranchSecuritySettingsAdminController(
            IBranchSecuritySettingsAppService branchSecuritySettingsAppService)
        {
            _branchSecuritySettingsAppService = branchSecuritySettingsAppService;
        }

        [HttpPut]
        public Task<BranchSecuritySettingsDto> UpdateSettingsAsync(UpdateBranchSecuritySettingsDto input)
        {
            return _branchSecuritySettingsAppService.UpdateSettingsAsync(input);
        }
    }
}
