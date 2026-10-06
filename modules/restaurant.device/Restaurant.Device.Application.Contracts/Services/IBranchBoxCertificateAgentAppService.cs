using Restaurant.Devices.Dtos;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// KUTUNUN çağırdığı LAN sertifikası ucu. Kimlik sırrıyla tanınır
    /// (heartbeat ve rollout ile aynı sözleşme); bulut kutuya sertifika İTMEZ, kutu çeker.
    /// </summary>
    public interface IBranchBoxCertificateAgentAppService : IApplicationService
    {
        Task<BranchBoxCertificateExchangeResponseDto> ExchangeAsync(BranchBoxCertificateExchangeRequestDto input);
    }

    /// <summary>
    /// Kiracının kendi kutusunun sertifika özeti (terminallerin adı).
    /// Kutu döngüye hiç katılmadıysa null.
    /// </summary>
    public interface IBranchBoxCertificateAppService : IApplicationService
    {
        Task<BranchBoxCertificateSummaryDto?> GetAsync(System.Guid branchBoxId);
    }

    /// <summary>Filonun sertifika görünümü (host); en acil durum başta.</summary>
    public interface IHostBranchBoxCertificateAppService : IApplicationService
    {
        Task<Volo.Abp.Application.Dtos.PagedResultDto<HostBranchBoxCertificateDto>> GetListAsync(GetHostBranchBoxCertificatesDto input);

        Task<HostBranchBoxCertificateDto?> GetAsync(System.Guid branchBoxId);
    }
}
