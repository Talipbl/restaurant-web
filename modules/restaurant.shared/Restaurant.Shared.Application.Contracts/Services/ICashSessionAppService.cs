using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Organizations
{
    /// <summary>bkz. REST-216 - kasa oturumu açma/kapama ve nakit giriş/çıkış hareketleri.</summary>
    public interface ICashSessionAppService : IApplicationService
    {
        /// <summary>Çağıran kullanıcının o an açık oturumu, yoksa null.</summary>
        Task<CashSessionDto?> GetCurrentAsync();

        /// <summary>Seçili şubedeki açık kasa oturumları. Gün sonu öncesi yönetici mutabakatı için kullanılır.</summary>
        Task<List<CashSessionDto>> GetOpenForCurrentOrganizationUnitAsync();

        Task<CashSessionDto> GetAsync(Guid id);

        Task<List<CashMovementDto>> GetMovementsAsync(Guid cashSessionId);

        /// <summary>Çağıran kullanıcı için (o anki OU'da) yeni bir kasa oturumu açar.</summary>
        Task<CashSessionDto> OpenAsync(OpenCashSessionDto input);

        /// <summary>
        /// Oturumu kapatır; beklenen nakit (açılış florası + nakit satış + nakit girişleri - nakit
        /// çıkışları [+ ayar açıksa nakit bahşiş]) hesaplanıp sayılan nakitle karşılaştırılır.
        /// </summary>
        Task<CashSessionDto> CloseAsync(Guid id, CloseCashSessionDto input);

        /// <summary>Açık bir oturuma açıklaması zorunlu nakit giriş/çıkış hareketi ekler.</summary>
        Task<CashMovementDto> AddMovementAsync(Guid cashSessionId, AddCashMovementDto input);

        /// <summary>
        /// bkz. REST-220 - kasa raporu: verilen iş günü aralığındaki (bkz. GetCashSessionReportInput
        /// - OrganizationUnitId'nin DayStartHour'u üzerinden hesaplanır) KAPANMIŞ oturumların
        /// mutabakat satırları, en yeni önce.
        /// </summary>
        Task<PagedResultDto<CashSessionReportItemDto>> GetSessionReportAsync(GetCashSessionReportInput input);

        /// <summary>bkz. REST-220 - kasiyer/vardiya bazında karşılaştırma; sistematik açık veren kasiyer öne çıkar.</summary>
        Task<List<CashierComparisonDto>> GetCashierComparisonAsync(GetCashSessionReportInput input);

        /// <summary>bkz. REST-220 kabul kriteri "Dışa aktarım" - GetSessionReportAsync ile AYNI filtre, tam liste (sayfalanmamış), UTF-8 CSV.</summary>
        Task<byte[]> ExportSessionReportAsync(GetCashSessionReportInput input);
    }
}
