using Microsoft.AspNetCore.Authorization;
using Restaurant.Shared.Samples.Dtos;
using System.Threading.Tasks;

namespace Restaurant.Shared.Samples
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
