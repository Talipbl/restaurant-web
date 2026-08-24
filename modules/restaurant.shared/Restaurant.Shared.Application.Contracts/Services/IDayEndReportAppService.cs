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
        /// <summary>
        /// bkz. REST-215 sonrası düzeltme - parametre BİLEREK "id" (BusinessDay'in DEĞİL, bu
        /// AppService'in kendi kaynağının - id, businessDayId ile AYNI değeri taşır, bkz.
        /// DayEndReportManager.GetByBusinessDayIdAsync) adını taşır: ABP'nin conventional controller
        /// route üretimi, tek bir Guid parametresini yalnızca "id" adındaysa "{id}" YOL segmenti
        /// olarak tanır; aksi halde GetListAsync İLE AYNI temel route'a (GET api/app/day-end-report)
        /// düşüp Swagger üretimini "Conflicting method/path combination" hatasıyla çökertir - bu
        /// dosyanın TEK istisnası olarak (businessDayId) bu hataya yol açtığı tespit edildi.
        /// </summary>
        Task<DayEndReportDto> GetAsync(Guid id);

        Task<PagedResultDto<DayEndReportDto>> GetListAsync(GetDayEndReportListInput input);

        /// <summary>
        /// bkz. REST-219 kabul kriteri - "yeniden hesaplama ayrı ve işaretli bir işlem". Yalnızca
        /// KAPANMIŞ bir güne ait rapor yeniden üretilebilir; saklanan snapshot RegenerationCount
        /// artırılarak (denetim izi kaybolmadan) değiştirilir.
        /// </summary>
        Task<DayEndReportDto> RegenerateAsync(Guid id);

        /// <summary>bkz. REST-219 kabul kriteri "Yazdırma / dışa aktarım desteği".</summary>
        Task<byte[]> ExportAsync(Guid id);
    }
}
