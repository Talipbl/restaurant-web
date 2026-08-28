using System;
using System.Threading.Tasks;
using Restaurant.Order.Dtos;

namespace Restaurant.Order.Services
{
    /// <summary>
    /// Gün sonu raporları ve diğer sipariş raporları için sorgulama servisidir. Bu servis, sipariş verilerini analiz ederek çeşitli raporları oluşturmak için kullanılır.
    /// </summary>
    public interface IOrderReportQueryService
    {
        /// <summary>
        /// Belirli bir organizasyon birimi için belirli bir tarih aralığındaki iş günü satış özetini getirir.
        /// </summary>
        Task<BusinessDaySalesSummaryDto> GetBusinessDaySalesSummaryAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime);

        /// <summary>
        /// Belirli bir organizasyon birimi için belirli bir tarih aralığındaki iş günü satış detaylarını getirir.
        /// </summary>
        Task<BusinessDayLineSalesDto> GetBusinessDayLineSalesAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime);

        /// <summary>
        /// Belirli bir organizasyon birimi için belirli bir tarih aralığındaki saatlik yoğunluk verilerini getirir.
        /// </summary>
        Task<HourlyDensityFactsDto> GetHourlyDensityFactsAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime);

        /// <summary>
        /// Belirli bir organizasyon birimi için belirli bir tarih aralığındaki mutfak performans verilerini getirir.
        /// </summary>
        Task<KitchenPerformanceFactsDto> GetKitchenPerformanceFactsAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime);
    }
}
