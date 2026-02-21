using AutoMapper.Internal.Mappers;
using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.DTOs;
using Restaurant.Inventory.Services;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp.Guids;

namespace Restaurant.Inventory.Services
{
    public class SampleAppService : AppService, ISampleAppService
    {
        public Task<SampleDto> GetAsync()
        {
            return Task.FromResult(
                new SampleDto
                {
                    Value = 42
                }
            );
        }

        [Authorize]
        public Task<SampleDto> GetAuthorizedAsync()
        {
            return Task.FromResult(
                new SampleDto
                {
                    Value = 42
                }
            );
        }
    }
}
