using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Organizations
{
    /// <summary>bkz. REST-216 - kasa oturumu açma/kapama ve nakit giriş/çıkış hareketleri.</summary>
    public interface ICashSessionAppService : IApplicationService
    {
        /// <summary>Çağıran kullanıcının o an açık oturumu, yoksa null.</summary>
        Task<CashSessionDto?> GetCurrentAsync();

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
    }
}
