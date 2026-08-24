using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers
{
    /// <summary>bkz. ICashSessionAppService sınıf üstü açıklaması (REST-216) - kasa oturumu açma/kapama ve nakit giriş/çıkış hareketleri.</summary>
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
    [Route("api/shared/cash-sessions")]
    public class CashSessionController : AbpControllerBase
    {
        private readonly ICashSessionAppService _cashSessionAppService;

        public CashSessionController(ICashSessionAppService cashSessionAppService)
        {
            _cashSessionAppService = cashSessionAppService;
        }

        /// <summary>Çağıran kullanıcının o an açık oturumu, yoksa null.</summary>
        [HttpGet("current")]
        public async Task<CashSessionDto?> GetCurrentAsync()
        {
            return await _cashSessionAppService.GetCurrentAsync();
        }

        [HttpGet("open")]
        public async Task<List<CashSessionDto>> GetOpenForCurrentOrganizationUnitAsync()
        {
            return await _cashSessionAppService.GetOpenForCurrentOrganizationUnitAsync();
        }

        [HttpGet("{id}")]
        public async Task<CashSessionDto> GetAsync(Guid id)
        {
            return await _cashSessionAppService.GetAsync(id);
        }

        [HttpGet("{cashSessionId}/movements")]
        public async Task<List<CashMovementDto>> GetMovementsAsync(Guid cashSessionId)
        {
            return await _cashSessionAppService.GetMovementsAsync(cashSessionId);
        }

        /// <summary>Çağıran kullanıcı için (o anki OU'da) yeni bir kasa oturumu açar.</summary>
        [HttpPost("open")]
        public async Task<CashSessionDto> OpenAsync([FromBody] OpenCashSessionDto input)
        {
            return await _cashSessionAppService.OpenAsync(input);
        }

        /// <summary>Oturumu kapatır; beklenen nakit sayılan nakitle karşılaştırılır.</summary>
        [HttpPost("{id}/close")]
        public async Task<CashSessionDto> CloseAsync(Guid id, [FromBody] CloseCashSessionDto input)
        {
            return await _cashSessionAppService.CloseAsync(id, input);
        }

        /// <summary>Açık bir oturuma açıklaması zorunlu nakit giriş/çıkış hareketi ekler.</summary>
        [HttpPost("{cashSessionId}/movements")]
        public async Task<CashMovementDto> AddMovementAsync(Guid cashSessionId, [FromBody] AddCashMovementDto input)
        {
            return await _cashSessionAppService.AddMovementAsync(cashSessionId, input);
        }

        /// <summary>bkz. REST-220 - kasa raporu: verilen iş günü aralığındaki KAPANMIŞ oturumların mutabakat satırları.</summary>
        [HttpGet("report")]
        public async Task<PagedResultDto<CashSessionReportItemDto>> GetSessionReportAsync([FromQuery] GetCashSessionReportInput input)
        {
            return await _cashSessionAppService.GetSessionReportAsync(input);
        }

        /// <summary>bkz. REST-220 - kasiyer/vardiya bazında karşılaştırma.</summary>
        [HttpGet("report/cashier-comparison")]
        public async Task<List<CashierComparisonDto>> GetCashierComparisonAsync([FromQuery] GetCashSessionReportInput input)
        {
            return await _cashSessionAppService.GetCashierComparisonAsync(input);
        }

        /// <summary>bkz. REST-220 kabul kriteri "Dışa aktarım" - GetSessionReportAsync İLE AYNI filtre, tam liste, UTF-8 CSV.</summary>
        [HttpGet("report/export")]
        public async Task<FileContentResult> ExportSessionReportAsync([FromQuery] GetCashSessionReportInput input)
        {
            var bytes = await _cashSessionAppService.ExportSessionReportAsync(input);
            return File(bytes, "text/csv; charset=utf-8", $"kasa-mutabakat-{input.FromBusinessDate:yyyy-MM-dd}-{input.ToBusinessDate:yyyy-MM-dd}.csv");
        }
    }
}
