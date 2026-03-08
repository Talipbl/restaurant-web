using Restaurant.Shared.Samples.Dtos;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Samples
{
    public interface ISampleAppService : IApplicationService
    {
        Task<SampleDto> GetAsync();

        Task<SampleDto> GetAuthorizedAsync();
    }
}
