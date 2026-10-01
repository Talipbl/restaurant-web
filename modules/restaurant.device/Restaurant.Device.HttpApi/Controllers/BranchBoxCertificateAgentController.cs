using Microsoft.AspNetCore.Mvc;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Services;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Auditing;

namespace Restaurant.Devices.Controllers
{
    /// <summary>
    /// bkz. REST-331 Faz 4 - kutunun LAN sertifikası ucu (heartbeat'le aynı önek ve kimlik modeli).
    /// Kutu çeker: adını öğrenir, CSR gönderir, verilmiş sertifikayı alır.
    /// </summary>
    [Area(DevicesRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = DevicesRemoteServiceConsts.RemoteServiceName)]
    [Route("api/devices/branch-boxes")]
    public class BranchBoxCertificateAgentController : AbpControllerBase
    {
        private readonly IBranchBoxCertificateAgentAppService _agentAppService;

        public BranchBoxCertificateAgentController(IBranchBoxCertificateAgentAppService agentAppService)
        {
            _agentAppService = agentAppService;
        }

        [HttpPost("certificate")]
        [DisableAuditing]
        public Task<BranchBoxCertificateExchangeResponseDto> ExchangeAsync([FromBody] BranchBoxCertificateExchangeRequestDto input)
        {
            return _agentAppService.ExchangeAsync(input);
        }
    }
}
