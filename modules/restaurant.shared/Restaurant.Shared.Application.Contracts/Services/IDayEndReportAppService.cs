using System;
using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Organizations
{
    /// <summary>bkz. REST-219 - gün sonu (Z) raporu görüntüleme/listeleme/dışa aktarım. Üretim, YALNIZCA BusinessDayAppService.CloseAsync tarafından tetiklenir - burada bir CreateAsync YOKTUR.</summary>
    public interface IDayEndReportAppService : IApplicationService
    {
        Task<DayEndReportDto> GetAsync(Guid businessDayId);

        Task<PagedResultDto<DayEndReportDto>> GetListAsync(GetDayEndReportListInput input);

        /// <summary>
        /// bkz. REST-219 kabul kriteri - "yeniden hesaplama ayrı ve işaretli bir işlem". Yalnızca
        /// KAPANMIŞ bir güne ait rapor yeniden üretilebilir; saklanan snapshot RegenerationCount
        /// artırılarak (denetim izi kaybolmadan) değiştirilir.
        /// </summary>
        Task<DayEndReportDto> RegenerateAsync(Guid businessDayId);

        /// <summary>bkz. REST-219 kabul kriteri "Yazdırma / dışa aktarım desteği".</summary>
        Task<byte[]> ExportAsync(Guid businessDayId);
    }
}
