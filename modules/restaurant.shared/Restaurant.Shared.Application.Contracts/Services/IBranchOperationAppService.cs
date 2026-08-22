using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// bkz. REST-208 - tenant genelinde şu an dondurulmuş şubelerin, "hangi şube" ve "ne kadar
    /// süredir" bilgisini bir arada gösterir. Yazma (dondurma/çözme) burada YOKTUR - yalnızca sayım
    /// akışından yapılır (bkz. IBranchOperationGuard/BranchOperationStateManager, REST-207).
    /// </summary>
    public interface IBranchOperationAppService : IApplicationService
    {
        Task<List<FrozenBranchWarningDto>> GetFrozenBranchesAsync();
    }
}
