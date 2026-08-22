using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// bkz. REST-211 - kör sayım sırasında stok miktarı görünürlük kısıtı. Tek doğruluk kaynağı:
    /// "bu OU şu an dondurulmuş MU ve mevcut kullanıcının ViewSystemStock izni YOK MU" sorusunu
    /// yanıtlar. Beş+bir okuma yüzeyi (Ingredient, LowStock, OrderSuggestion, ProductionOrder
    /// önizleme, StockCount sayım ekranı) bu tek servis üzerinden karar verir - mantık tekrarlanmaz.
    /// </summary>
    public interface IStockVisibilityGuard: ITransientDependency
    {
        /// <summary>Verilen OU id'lerinden hangileri şu an "gizli" (donmuş + kullanıcı yetkisiz) - tek toplu sorgu.</summary>
        Task<HashSet<Guid>> GetHiddenOrganizationUnitIdsAsync(IEnumerable<Guid> organizationUnitIds);
    }
}
