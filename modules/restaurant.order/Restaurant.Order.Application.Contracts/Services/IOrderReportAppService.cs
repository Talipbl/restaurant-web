using System;
using System.Threading.Tasks;
using Restaurant.Order.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Order.Services
{
    /// <summary>
    /// Gün sonu raporları ve diğer sipariş raporları için uygulama servisidir. Bu servis, sipariş verilerini analiz ederek çeşitli raporları oluşturmak ve yönetmek için kullanılır.
    /// </summary>
    public interface IOrderReportAppService : IApplicationService
    {
        /// <summary>
        /// İndirim/marj raporu; kampanya bazında kullanım/indirim/marj kırılımı ve kampanyalı/kampanyasız marj karşılaştırması.
        /// </summary>
        Task<DiscountMarginReportDto> GetDiscountMarginReportAsync(DateTime fromDate, DateTime toDate, Guid? organizationUnitId = null);

        /// <summary>
        /// İş günü bazlı satış raporu; kapanmış siparişler, iş günü aralığı, toplam ciro ve toplam maliyet.
        /// </summary>
        Task<BusinessDaySalesSummaryDto> GetBusinessDaySalesSummaryAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime);

        /// <summary>
        /// İş günü bazlı satış raporu; kapanmış siparişler, iş günü aralığı, toplam ciro ve toplam maliyet. GetBusinessDaySalesSummaryAsync İLE PARALEL, ondan BAĞIMSIZ bir sorgu.
        /// </summary>
        Task<BusinessDayLineSalesDto> GetBusinessDayLineSalesAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime);

        /// <summary>
        /// Saatlik satış yoğunluğu (gün×saat ısı haritası) raporunun ham veri
        /// kaynağı. GetBusinessDayLineSalesAsync İLE PARALEL, ondan BAĞIMSIZ bir sorgu.
        /// </summary>
        Task<HourlyDensityFactsDto> GetHourlyDensityFactsAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime);

        /// <summary>
        /// Mutfak performans raporu; mutfak departmanı bazında sipariş hazırlama süresi, sipariş başına satır sayısı ve mutfak yoğunluğu. GetBusinessDayLineSalesAsync İLE PARALEL, ondan BAĞIMSIZ bir sorgu.
        /// </summary>
        Task<KitchenPerformanceFactsDto> GetKitchenPerformanceFactsAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime);

        /// <summary>
        /// İş günü bazlı adisyon (denetim) raporu.
        /// </summary>
        Task<PagedResultDto<OrderReportListItemDto>> GetOrderReportListAsync(GetOrderReportListInput input);

        /// <summary>
        /// Sipariş bazlı adisyon (denetim) raporu; sipariş detayları, ürünler, indirimler, ödemeler ve personel bilgileri.
        /// </summary>
        Task<OrderReportDetailDto> GetReportDetailAsync(Guid id);

        /// <summary>
        /// Açık siparişler; masa bazlı, departman bazlı, personel bazlı, sipariş durumu bazlı filtreleme.
        /// </summary>
        Task<List<OpenOrderDto>> GetOpenOrdersAsync(GetOpenOrdersInput input);

        /// <summary>
        /// Sipariş bazlı adisyon (denetim) raporunun Excel veya PDF formatında dışa aktarımı.
        /// </summary>
        Task<byte[]> ExportOrderReportAsync(GetOrderReportListInput input);

        /// <summary>
        /// Kampanya kullanım raporu; kampanya bazında kullanım/indirim/marj kırılımı ve kampanyalı/kampanyasız marj karşılaştırması.
        /// </summary>
        Task<CampaignUsageReportDto> GetCampaignUsageReportAsync(GetCampaignUsageReportInput input);

        /// <summary>
        /// Kampanya kullanım raporunun Excel veya PDF formatında dışa aktarımı.
        /// </summary>
        Task<byte[]> ExportCampaignUsageReportAsync(GetCampaignUsageReportInput input);

        /// <summary>bkz. REST-225 - İptal/İkram/Zayi denetim raporu; tür/sebep/personel(oran)/ürün kırılımı ve sıra dışı davranış vurgusu.</summary>
        Task<VoidCompWasteReportDto> GetVoidCompWasteReportAsync(GetVoidCompWasteReportInput input);

        Task<byte[]> ExportVoidCompWasteReportAsync(GetVoidCompWasteReportInput input);

        /// <summary>
        /// Masa devir hızı, ortalama oturum süresi, masa başına ciro ve doluluk oranı.
        /// </summary>
        Task<TableTurnoverReportDto> GetTableTurnoverReportAsync(GetTableTurnoverReportInput input);

        Task<byte[]> ExportTableTurnoverReportAsync(GetTableTurnoverReportInput input);

        /// <summary>
        /// Bahşiş raporu; personel bazında bahşiş tutarı, bahşiş oranı ve bahşiş dağılımı.
        /// </summary>
        Task<TipReportDto> GetTipReportAsync(GetTipReportInput input);

        /// <summary>
        /// Bahşiş raporunun Excel veya PDF formatında dışa aktarımı.
        /// </summary>
        Task<byte[]> ExportTipReportAsync(GetTipReportInput input);

        /// <summary>
        /// Garson performans raporu; kimlik Order.CreatorId yaklaşıklığı (bkz. StaffPerformanceReportDto sınıf üstü açıklaması).
        /// </summary>
        Task<StaffPerformanceReportDto> GetStaffPerformanceReportAsync(GetStaffPerformanceReportInput input);

        /// <summary>
        /// Garson performans raporunun Excel veya PDF formatında dışa aktarımı.
        /// </summary>
        Task<byte[]> ExportStaffPerformanceReportAsync(GetStaffPerformanceReportInput input);
    }
}
