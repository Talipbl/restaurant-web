using Restaurant.Devices.Dtos;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// bkz. REST-331 Faz 4 - KUTUNUN çağırdığı LAN sertifikası ucu. Kimlik sırrıyla tanınır
    /// (heartbeat ve rollout ile aynı sözleşme); bulut kutuya sertifika İTMEZ, kutu çeker.
    /// </summary>
    public interface IBranchBoxCertificateAgentAppService : IApplicationService
    {
        Task<BranchBoxCertificateExchangeResponseDto> ExchangeAsync(BranchBoxCertificateExchangeRequestDto input);
    }
}
