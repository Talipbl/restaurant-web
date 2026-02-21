using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Services;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Inventory.DTOs
{
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/sample")]
    public class SampleController : AbpController, ISampleAppService
    {
        private readonly ISampleAppService _sampleAppService;
        public SampleController(ISampleAppService sampleAppService)
        {
            _sampleAppService = sampleAppService;
        }   

        [HttpGet]
        public Task<SampleDto> GetAsync()
        {
            return _sampleAppService.GetAsync();
        }

        [HttpGet]
        [Route("authorized")]
        [Authorize]
        public Task<SampleDto> GetAuthorizedAsync()
        {
            return _sampleAppService.GetAuthorizedAsync();
        }
    }
}
