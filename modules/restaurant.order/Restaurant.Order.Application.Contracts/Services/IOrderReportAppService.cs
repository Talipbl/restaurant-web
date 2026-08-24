using System;
using System.Threading.Tasks;
using Restaurant.Order.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Order.Services
{
    /// <summary>
    /// bkz. REST-215 sonrası refactor - REST-219→229 arasında IOrderAppService'e biriken salt-okunur
    /// raporlama uç noktaları buraya taşındı; sipariş YAŞAM DÖNGÜSÜNÜ (CRUD/mutfak akışı/ödeme -
    /// IOrderAppService'te kalır) DEĞİŞTİREN hiçbir metot burada YOKTUR. Cross-module tüketiciler
    /// (Shared modülü - SalesReportAppService/KitchenPerformanceAppService/DayEndReportGenerator)
    /// IOrderAppService yerine bunu enjekte eder.
    /// </summary>
    public interface IOrderReportAppService : IApplicationService
    {
        /// <summary>
        /// bkz. REST-185 - eligibleLines (terminal olmayan) satırların brüt/net tutarlarından
        /// marj hesaplar; TotalDiscountAmount TÜM satırlar (terminal DAHİL) üzerinden - bkz.
        /// OrderLine.DiscountAmount "ne kadar indirim verdik" felsefesi (REST-204).
        /// </summary>
        Task<DiscountMarginReportDto> GetDiscountMarginReportAsync(DateTime fromDate, DateTime toDate, Guid? organizationUnitId = null);

        /// <summary>
        /// bkz. REST-219 - gün sonu (Z) raporunun Satış bölümü için tek toplu sorgu. fromDateTime/
        /// toDateTime, çağıran tarafın (BusinessDay.OpenedAt/ClosedAt - iş gününün GERÇEK açık kaldığı
        /// aralık) önceden hesapladığı sınırlardır; bu metot iş günü/takvim günü ayrımı YAPMAZ.
        /// </summary>
        Task<BusinessDaySalesSummaryDto> GetBusinessDaySalesSummaryAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime);

        /// <summary>
        /// bkz. REST-222 - satış raporunun (SalesReportAppService, Shared modülü) HAM veri kaynağı.
        /// GetBusinessDaySalesSummaryAsync (REST-219) İLE AYNI kapsam (kapanmış siparişler, iş günü
        /// aralığı) ama ÖNCEDEN toplanmamış - satır ve modifier seçimi bazında ham gerçekler döner,
        /// gruplama çağıran tarafın işidir (bkz. BusinessDayLineSalesDto sınıf üstü açıklaması).
        /// </summary>
        Task<BusinessDayLineSalesDto> GetBusinessDayLineSalesAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime);

        /// <summary>
        /// bkz. REST-224 - saatlik satış yoğunluğu (gün×saat ısı haritası) raporunun ham veri
        /// kaynağı. GetBusinessDayLineSalesAsync (REST-222) İLE PARALEL, ondan BAĞIMSIZ bir sorgu.
        /// </summary>
        Task<HourlyDensityFactsDto> GetHourlyDensityFactsAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime);

        /// <summary>
        /// bkz. REST-229 - mutfak hazırlık süresi raporunun ham veri kaynağı. Sipariş DURUMUNDAN
        /// (Open/Closed/Cancelled) BAĞIMSIZ - bir satırın hazırlanma süresi, siparişin SONRADAN
        /// kapanıp kapanmadığından etkilenmez (bkz. GetVoidCompWasteReportAsync İLE AYNI gerekçe -
        /// bu "satış" değil "operasyon" ölçümüdür).
        /// </summary>
        Task<KitchenPerformanceFactsDto> GetKitchenPerformanceFactsAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime);

        /// <summary>
        /// bkz. REST-221 - iş günü bazlı adisyon (denetim) raporu. GetCashSessionReportInput/
        /// GetSessionReportAsync (REST-220) İLE AYNI FromBusinessDate/ToBusinessDate + DayStartHour
        /// deseni.
        /// </summary>
        Task<PagedResultDto<OrderReportListItemDto>> GetOrderReportListAsync(GetOrderReportListInput input);

        /// <summary>bkz. REST-221 kabul kriteri "Adisyon detayı" - modifier/indirim/satır durumu/ödeme kırılımı mevcut OrderLineDto/PaymentDto üzerinden.</summary>
        Task<OrderReportDetailDto> GetReportDetailAsync(Guid id);

        /// <summary>bkz. REST-221 kabul kriteri "Açık adisyon listesi" - ANLIK görünüm, süre bilgisi ve uzun-açık vurgusuyla.</summary>
        Task<System.Collections.Generic.List<OpenOrderDto>> GetOpenOrdersAsync(GetOpenOrdersInput input);

        /// <summary>bkz. REST-221 kabul kriteri "Yazdırma / dışa aktarım" - GetOrderReportListAsync İLE AYNI filtre, tam liste, CSV.</summary>
        Task<byte[]> ExportOrderReportAsync(GetOrderReportListInput input);

        /// <summary>bkz. REST-228 - kampanya bazında kullanım/indirim/marj kırılımı; kampanyalı/kampanyasız marj karşılaştırması.</summary>
        Task<CampaignUsageReportDto> GetCampaignUsageReportAsync(GetCampaignUsageReportInput input);

        Task<byte[]> ExportCampaignUsageReportAsync(GetCampaignUsageReportInput input);

        /// <summary>bkz. REST-225 - İptal/İkram/Zayi denetim raporu; tür/sebep/personel(oran)/ürün kırılımı ve sıra dışı davranış vurgusu.</summary>
        Task<VoidCompWasteReportDto> GetVoidCompWasteReportAsync(GetVoidCompWasteReportInput input);

        Task<byte[]> ExportVoidCompWasteReportAsync(GetVoidCompWasteReportInput input);

        /// <summary>bkz. REST-226 - masa devir hızı, ortalama oturum süresi, masa başına ciro ve doluluk oranı.</summary>
        Task<TableTurnoverReportDto> GetTableTurnoverReportAsync(GetTableTurnoverReportInput input);

        Task<byte[]> ExportTableTurnoverReportAsync(GetTableTurnoverReportInput input);

        /// <summary>bkz. REST-227 - bahşiş ölçüm/raporlama; dağıtım (havuz) hesabı KAPSAM DIŞI.</summary>
        Task<TipReportDto> GetTipReportAsync(GetTipReportInput input);

        Task<byte[]> ExportTipReportAsync(GetTipReportInput input);

        /// <summary>bkz. REST-223 - garson performans raporu; kimlik Order.CreatorId yaklaşıklığı (bkz. StaffPerformanceReportDto sınıf üstü açıklaması).</summary>
        Task<StaffPerformanceReportDto> GetStaffPerformanceReportAsync(GetStaffPerformanceReportInput input);

        Task<byte[]> ExportStaffPerformanceReportAsync(GetStaffPerformanceReportInput input);
    }
}
