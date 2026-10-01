using Restaurant.Devices.Dtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// bkz. REST-281, REST-322 - şube kutusunun <b>kiracı</b> yüzeyi.
    ///
    /// İki farklı çağıran vardır ve yetkilendirmeleri de farklıdır:
    /// <list type="bullet">
    /// <item><b>Kiracı yöneticisi:</b> kendi kutularını görür. Kurulum, provizyon ve geçişin
    /// yürütülmesi burada YOKTUR — onlar <see cref="IHostBranchBoxAppService"/>'tedir.</item>
    /// <item><b>Kutunun kendisi</b> (makine): <see cref="EnrollAsync"/> ve
    /// <see cref="HeartbeatAsync"/> çağırır. Kullanıcı oturumu yoktur; kutu kendini kimlik
    /// sırrıyla tanıtır, bu yüzden bu iki uç nokta izinle DEĞİL sırla korunur.</item>
    /// </list>
    /// </summary>
    public interface IBranchBoxAppService : IApplicationService
    {
        /// <summary>Kiracının kutuları; kiracı filtresi açıktır.</summary>
        Task<List<BranchBoxDto>> GetListAsync();

        Task<BranchBoxDto> GetAsync(Guid id);

        /* ========================================
         * KUTUNUN ÇAĞIRDIĞI UÇ NOKTALAR
         * ======================================== */

        /// <summary>Kutu, elindeki provizyon token'ıyla kalıcı kimlik sırrını alır.</summary>
        Task<EnrollBranchBoxResultDto> EnrollAsync(EnrollBranchBoxDto input);

        /// <summary>Kutunun sağlık bildirimi. Komut taşımaz; yalnızca durum taşır.</summary>
        Task<BranchBoxHeartbeatResultDto> HeartbeatAsync(BranchBoxHeartbeatDto input);
    }
}
