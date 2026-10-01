using System;
using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// Gün sonu raporları (DayEndReport) için uygulama servisi arayüzü. Bu servis, gün sonu raporlarının alınması, listelenmesi, yeniden hesaplanması ve dışa aktarılması gibi işlemleri sağlar.
    /// </summary>
    public interface IDayEndReportAppService : IApplicationService
    {
        /// <summary>
        /// Belirtilen ID'ye sahip gün sonu raporunu getirir.
        /// </summary>
        Task<DayEndReportDto> GetAsync(Guid id);

        /// <summary>
        /// Gün sonu raporlarını filtreleme ve sayfalı olarak listeleme işlemini yapar.
        /// </summary>
        Task<PagedResultDto<DayEndReportDto>> GetListAsync(GetDayEndReportListInput input);

        /// <summary>
        /// Belirtilen ID'ye sahip gün sonu raporunu yeniden hesaplar ve günceller.
        /// </summary>
        Task<DayEndReportDto> RegenerateAsync(Guid id);

        /// <summary>
        /// Gün sonu raporunu yazdırma veya dışa aktarma için bayt dizisi olarak döndürür.
        /// </summary>
        Task<byte[]> ExportAsync(Guid id);
    }
}