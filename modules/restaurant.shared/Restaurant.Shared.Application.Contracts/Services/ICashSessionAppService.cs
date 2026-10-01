using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// Kasa oturumu açma/kapama ve nakit giriş/çıkış hareketleri.
    /// </summary>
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
        /// Kasa oturum raporunu sayfalanmış olarak döner.
        /// </summary>
        Task<PagedResultDto<CashSessionReportItemDto>> GetSessionReportAsync(GetCashSessionReportInput input);

        /// <summary>
        /// Kasa oturum raporunu sayfalanmış olarak döner. Her satırda, aynı gün ve aynı vardiya için birden fazla oturum varsa, bunlar tek satırda toplanır.
        /// </summary>
        Task<List<CashierComparisonDto>> GetCashierComparisonAsync(GetCashSessionReportInput input);

        /// <summary>
        /// Kasa oturum raporunu Excel olarak döner.
        /// </summary>
        Task<byte[]> ExportSessionReportAsync(GetCashSessionReportInput input);
    }
}
