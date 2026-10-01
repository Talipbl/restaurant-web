using Restaurant.Sync.Dtos;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Sync.Services
{
    /// <summary>
    /// bkz. REST-326 - aktif kutunun yapılandırmasını yeniden bootstrap gerektirmeden aldığı
    /// kanal. Katalog ve kimlik kanallarıyla aynı sözleşme: kutu ÇEKER, bulut itmez.
    /// </summary>
    public interface IConfigurationSyncAppService : IApplicationService
    {
        Task<ConfigurationSnapshotDto> GetConfigurationAsync(ConfigurationSyncRequestDto input);
    }
}
