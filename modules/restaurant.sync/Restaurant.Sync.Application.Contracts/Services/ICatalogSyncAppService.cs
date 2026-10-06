using Restaurant.Sync.Dtos;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Sync.Services
{
    /// <summary>
    /// Kutunun katalog anlık görüntüsünü çektiği servis.
    ///
    /// Bu servis YALNIZCA kutu tarafından çağrılır ve kullanıcı oturumu yoktur; kimlik kutu
    /// sırrıyla doğrulanır (heartbeat ile aynı sözleşme). Kutu bir kullanıcı gibi
    /// oturum açsaydı, çalınan bir kutunun elinde kullanıcı parolası materyali bulunurdu -
    /// ADR'nin kutuda parola materyali tutmama kararı tam da bunu reddediyor.
    /// </summary>
    public interface ICatalogSyncAppService : IApplicationService
    {
        /// <summary>
        /// Kutunun elindeki sürümden sonra değişen katalog kayıtlarını döner. Kutu tanınmıyorsa
        /// veya iptal edilmişse istisna DEĞİL, <c>Accepted=false</c> döner.
        /// </summary>
        Task<CatalogSnapshotDto> GetCatalogAsync(CatalogSyncRequestDto input);
    }
}
