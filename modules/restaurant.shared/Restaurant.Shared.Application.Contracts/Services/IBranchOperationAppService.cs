using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// Şube operasyonları ile ilgili uygulama servislerini tanımlar. Bu servis, şubelerin donmuş (frozen) durumlarını yönetmek ve ilgili bilgileri almak için gerekli yöntemleri içerir.
    /// </summary>
    public interface IBranchOperationAppService : IApplicationService
    {
        /// <summary>
        /// Donmuş şubelerin listesini alır. Bu yöntem, donmuş şubeler hakkında bilgi içeren bir liste döndürür.
        /// </summary>
        /// <returns></returns>
        Task<List<FrozenBranchWarningDto>> GetFrozenBranchesAsync();
    }
}
