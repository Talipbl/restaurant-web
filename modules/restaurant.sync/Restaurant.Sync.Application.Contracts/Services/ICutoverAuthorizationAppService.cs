using Restaurant.Sync.Dtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Sync.Services
{
    /// <summary>
    /// bkz. REST-322 - cutover onayının kiracı ucu. Kiracının geçiş akışındaki tek yazma
    /// yetkisi; yürütme host tarafındadır.
    /// </summary>
    public interface ICutoverAuthorizationAppService : IApplicationService
    {
        /// <summary>Şubesi için geçiş onayı verir. Şube kutunun kaydından okunur.</summary>
        Task<CutoverAuthorizationDto> ApproveAsync(ApproveCutoverDto input);

        /// <summary>Verilmiş onayı geri alır; tüketilmiş onay geri alınamaz.</summary>
        Task<CutoverAuthorizationDto> RevokeAsync(Guid id, RevokeCutoverApprovalDto input);

        /// <summary>Kutunun onay geçmişi.</summary>
        Task<List<CutoverAuthorizationDto>> GetListForBoxAsync(Guid boxId);

        /// <summary>Kutunun açık onayı; yoksa null.</summary>
        Task<CutoverAuthorizationDto?> GetOpenForBoxAsync(Guid boxId);
    }
}
