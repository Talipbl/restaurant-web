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
    /// Şube güvenlik ayarlarının kutuda yayınlanan yüzeyi: yalnız OKUMA. Ayarı değiştirme fiili
    /// <c>BranchSecuritySettingsAdminController</c>'dadır ve yalnız bulut host'unda yayınlanır.
    ///
    /// <para>
    /// Okumanın kutuda yayınlanması bir güvenlik gereğidir: hareketsizlik kilidinin süresi
    /// (<c>InactivityLockTimeoutMinutes</c>) bu uçtan okunur. Uç yoksa istemci zamanlayıcıyı kurmaz
    /// ve <b>başıboş terminal otomatik kilitlenmez</b>; kilit ekranı çalıştığı için belirti görünmez.
    /// </para>
    ///
    /// <para>
    /// Yazma bilinçli olarak dışarıda: ayar kiracı otoritesindedir ve kutuda değiştirilse
    /// buluta hiç gitmez (bu ucun <c>[SyncCommand]</c>'i yok), bir sonraki yapılandırma
    /// aynasında ezilirdi.
    /// </para>
    /// </summary>
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [Authorize]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
    [Route("api/shared/branch-security-settings")]
    public class BranchSecuritySettingsController : AbpControllerBase
    {
        private readonly IBranchSecuritySettingsAppService _branchSecuritySettingsAppService;

        public BranchSecuritySettingsController(
            IBranchSecuritySettingsAppService branchSecuritySettingsAppService)
        {
            _branchSecuritySettingsAppService = branchSecuritySettingsAppService;
        }

        [HttpGet]
        public Task<BranchSecuritySettingsDto> GetSettingsAsync()
        {
            return _branchSecuritySettingsAppService.GetSettingsAsync();
        }
    }
}
