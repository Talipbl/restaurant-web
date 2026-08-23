using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Order.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Order.Services
{
    public interface IOrderAppService : IApplicationService
    {
        Task<OrderDto> GetAsync(Guid id);

        Task<PagedResultDto<OrderDto>> GetListAsync(GetOrderListDto input);

        /// <summary>
        /// O anki (ambient) şubede yeni, boş bir sipariş açar; sipariş numarası otomatik üretilir.
        /// </summary>
        Task<OrderDto> CreateAsync(CreateOrderDto input);

        Task<OrderDto> UpdateServiceContextAsync(Guid id, UpdateOrderServiceContextDto input);

        Task<OrderDto> AddLineAsync(Guid id, AddOrderLineDto input);

        Task<OrderDto> RemoveLineAsync(Guid id, int lineId);

        /// <summary>
        /// Siparişi kapatır - yalnızca tüm satırlar tamamlanmış (Teslim/İptal/İkram/Zayi) ve
        /// sipariş tam ödenmişse mümkündür (bkz. Order.Close). Stok düşümü mutfağa gönderme
        /// anında zaten yapıldığından, kapanışta ayrıca bir event yayınlanmaz.
        /// </summary>
        Task<OrderDto> CloseAsync(Guid id);

        /// <summary>
        /// Siparişi iptal eder. Başarılı olursa bilgilendirme amaçlı OrderCancelledEto, mutfağa
        /// gönderilmişken Zayi'ye dönüşen her satır için ayrıca bir OrderLineVoidedEto yayınlanır.
        /// </summary>
        Task<OrderDto> CancelAsync(Guid id, CancelOrderDto input);

        /// <summary>Seçili satırları Mutfakta'ya alır. Başarılı olursa OrderLineFiredEto yayınlanır.</summary>
        Task<OrderDto> FireLinesAsync(Guid id, OrderLineIdsDto input);

        Task<OrderDto> MarkLinesReadyAsync(Guid id, OrderLineIdsDto input);

        Task<OrderDto> MarkLinesDeliveredAsync(Guid id, OrderLineIdsDto input);

        /// <summary>
        /// bkz. REST-200/201: mutfak gerektirmeyen (StockMode≠Recipe, ör. kola) ürünleri
        /// InKitchen/Ready adımlarını atlayıp doğrudan Yeni'den Teslim'e geçirir. Reçeteli bir
        /// ürün seçilirse Order:ProductRequiresKitchenPreparation ile reddedilir. Başarılı olursa
        /// OrderLineDeliveredEto yayınlanır.
        /// </summary>
        Task<OrderDto> DeliverLinesDirectlyAsync(Guid id, OrderLineIdsDto input);

        /// <summary>Mutfağa hiç gönderilmemiş (Yeni) bir satırı iptal eder - stok hareketi olmadığından event yayınlanmaz.</summary>
        Task<OrderDto> VoidLineAsync(Guid id, int lineId);

        /// <summary>Fired bir satırı İkram olarak işaretler. Başarılı olursa OrderLineVoidedEto (Type=Comp) yayınlanır.</summary>
        Task<OrderDto> CompLineAsync(Guid id, int lineId);

        /// <summary>Fired bir satırı Zayi olarak işaretler. Başarılı olursa OrderLineVoidedEto (Type=Waste) yayınlanır.</summary>
        Task<OrderDto> WasteLineAsync(Guid id, int lineId, WasteOrderLineDto input);

        /// <summary>Siparişe ödeme ekler. Ödeme, kalan ödenmemiş tutarı aşamaz (bkz. Order.AddPayment).</summary>
        Task<OrderDto> AddPaymentAsync(Guid id, AddPaymentDto input);

        /// <summary>
        /// bkz. REST-204 - sipariş toplamına indirim uygular; satırlara brüt tutarlarıyla orantılı
        /// olarak (yuvarlama artığı en büyük satıra) dağıtılır. Ödeme alınmış bir siparişte
        /// reddedilir (bkz. Order.ApplyDiscount).
        /// </summary>
        Task<OrderDto> ApplyDiscountAsync(Guid id, ApplyDiscountDto input);

        /// <summary>
        /// bkz. REST-185 - belirli bir tarih aralığındaki (opsiyonel şube bazlı) siparişlerin
        /// indirimin kâr marjına etkisini (net fiyat üzerinden - bkz. REST-181) raporlar.
        /// </summary>
        Task<DiscountMarginReportDto> GetDiscountMarginReportAsync(DateTime fromDate, DateTime toDate, Guid? organizationUnitId = null);

        /// <summary>
        /// bkz. REST-208 - StockCountAppService.StartAsync, tam sayımı başlatıp şubeyi dondurmadan
        /// önce bu metotla açık (Status=Open) adisyon sayısını kontrol eder. Hassas sipariş verisi
        /// döndürmediğinden bilinçli olarak ayrı bir permission gerektirmez.
        /// </summary>
        Task<int> GetOpenOrderCountAsync(Guid organizationUnitId);

        /// <summary>
        /// bkz. REST-216 - CashSessionAppService.CloseAsync, kasa oturumunu kapatıp beklenen nakit
        /// hesabını çıkarmadan önce bu metotla o oturuma damgalı (Payment.CashSessionId) ödemelerin
        /// ödeme tipi bazında toplamını sorar. StockCountAppService'in GetOpenOrderCountAsync
        /// kullanımıyla AYNI cross-module desen (REST-208).
        /// </summary>
        Task<CashSessionPaymentSummaryDto> GetCashSessionPaymentSummaryAsync(Guid cashSessionId);

        /// <summary>
        /// bkz. REST-220 - CashSessionAppService.GetSessionReportAsync/GetCashierComparisonAsync,
        /// birden çok kasa oturumunu TEK seferde raporladığından GetCashSessionPaymentSummaryAsync'i
        /// oturum başına ayrı ayrı çağırmak (N cross-module round trip) yerine bu toplu sürüm
        /// kullanılır. Sonuçta olmayan (hiç ödemesi olmayan) bir cashSessionId için sözlükte satır
        /// YOKTUR - çağıran taraf eksik anahtarları sıfır toplam olarak yorumlamalı.
        /// </summary>
        Task<Dictionary<Guid, CashSessionPaymentSummaryDto>> GetCashSessionPaymentSummariesAsync(List<Guid> cashSessionIds);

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
        Task<List<OpenOrderDto>> GetOpenOrdersAsync(GetOpenOrdersInput input);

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
