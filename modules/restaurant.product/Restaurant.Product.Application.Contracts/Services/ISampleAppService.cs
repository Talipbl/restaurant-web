using Restaurant.Product.DTOs;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Product.Services
{
    public interface ISampleAppService : IApplicationService
    {
        Task<SampleDto> GetAsync();

        Task<SampleDto> GetAuthorizedAsync();
    }
}
