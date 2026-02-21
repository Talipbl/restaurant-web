using Restaurant.Inventory.DTOs;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    public interface ISampleAppService : IApplicationService
    {
        Task<SampleDto> GetAsync();

        Task<SampleDto> GetAuthorizedAsync();
    }
}
