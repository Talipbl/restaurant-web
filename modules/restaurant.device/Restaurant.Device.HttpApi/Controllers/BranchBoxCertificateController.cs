using Microsoft.AspNetCore.Mvc;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Devices.Controllers
{
    /// <summary>
    /// bkz. REST-331 Faz 5/6 - kiracının kutu sertifikası özeti: terminallerin bağlanacağı ad,
    /// durum ve bitiş. Kutu döngüye katılmadıysa 204.
    /// </summary>
    [Area(DevicesRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = DevicesRemoteServiceConsts.RemoteServiceName)]
    [Route("api/devices/branch-boxes")]
    public class BranchBoxCertificateController : AbpControllerBase
    {
        private readonly IBranchBoxCertificateAppService _certificateAppService;

        public BranchBoxCertificateController(IBranchBoxCertificateAppService certificateAppService)
        {
            _certificateAppService = certificateAppService;
        }

        [HttpGet("{id}/certificate")]
        public Task<BranchBoxCertificateSummaryDto?> GetAsync(Guid id)
        {
            return _certificateAppService.GetAsync(id);
        }
    }

    /// <summary>bkz. REST-331 Faz 5/6 - filonun sertifika görünümü (host), en acil durum başta.</summary>
    [Area(DevicesRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = DevicesRemoteServiceConsts.RemoteServiceName)]
    [Route("api/host/devices/branch-box-certificates")]
    public class HostBranchBoxCertificateController : AbpControllerBase
    {
        private readonly IHostBranchBoxCertificateAppService _certificateAppService;

        public HostBranchBoxCertificateController(IHostBranchBoxCertificateAppService certificateAppService)
        {
            _certificateAppService = certificateAppService;
        }

        [HttpGet]
        public Task<PagedResultDto<HostBranchBoxCertificateDto>> GetListAsync([FromQuery] GetHostBranchBoxCertificatesDto input)
        {
            return _certificateAppService.GetListAsync(input);
        }

        [HttpGet("{branchBoxId}")]
        public Task<HostBranchBoxCertificateDto?> GetAsync(Guid branchBoxId)
        {
            return _certificateAppService.GetAsync(branchBoxId);
        }
    }
}
