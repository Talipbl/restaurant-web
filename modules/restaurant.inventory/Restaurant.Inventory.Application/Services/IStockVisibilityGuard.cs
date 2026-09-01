using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Donmuş OU'larda stok görünürlüğü kararını verir.
    /// Mantık tek yerde toplanır.
    /// </summary>
    public interface IStockVisibilityGuard: ITransientDependency
    {
        /// <summary>Verilen OU id'lerinden hangileri şu an "gizli" (donmuş + kullanıcı yetkisiz) - tek toplu sorgu.</summary>
        Task<HashSet<Guid>> GetHiddenOrganizationUnitIdsAsync(IEnumerable<Guid> organizationUnitIds);
    }
}
