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
    /// <c>BranchSecuritySettingsAdminController</c>'dadır ve yalnız bulut host'unda yayınlanır
    /// (bkz. REST-325).
    ///
    /// <para>
    /// Okumanın kutuda yayınlanması bir güvenlik gereğidir, kolaylık değil: hareketsizlik
    /// kilidinin süresi (<c>InactivityLockTimeoutMinutes</c>) bu uçtan okunuyor. Kutuda uç
    /// yokken istemci ayarı çekemiyor, zamanlayıcıyı hiç kurmuyor ve <b>şube terminali
    /// başıboş kaldığında otomatik kilitlenmiyordu</b>. Belirti sessizdi: kilit ekranı ve
    /// zorlama ara katmanı kutuda düzgün çalıştığı için her şey yolunda görünüyordu — eksik
    /// olan yalnız onları besleyen ayardı.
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
