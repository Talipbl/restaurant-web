using AutoMapper.Internal.Mappers;
using Microsoft.AspNetCore.Authorization;
using Restaurant.Product.DTOs;
using Restaurant.Product.Services;
using System.Text;
using System.Threading.Tasks;

namespace Restaurant.Product.Services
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
