using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers
{
    /// <summary>Kasa oturumu açma, kapama ve nakit hareketleri.</summary>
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

        [HttpGet("{id:guid}")]
        public async Task<CashSessionDto> GetAsync(Guid id)
        {
            return await _cashSessionAppService.GetAsync(id);
        }

        [HttpGet("{cashSessionId:guid}/movements")]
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
        [HttpPost("{id:guid}/close")]
        public async Task<CashSessionDto> CloseAsync(Guid id, [FromBody] CloseCashSessionDto input)
        {
            return await _cashSessionAppService.CloseAsync(id, input);
        }

        /// <summary>Açık bir oturuma açıklaması zorunlu nakit giriş/çıkış hareketi ekler.</summary>
        [HttpPost("{cashSessionId:guid}/movements")]
        public async Task<CashMovementDto> AddMovementAsync(Guid cashSessionId, [FromBody] AddCashMovementDto input)
        {
            return await _cashSessionAppService.AddMovementAsync(cashSessionId, input);
        }

    }
}
