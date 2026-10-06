using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Products.Entities;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Settings;
using Restaurant.Recipes;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Settings;

namespace Restaurant.Sync.Replay;

/// <summary>
/// Eski katalogla oluşan satış sessizce yeni fiyat/reçeteyle uygulanmaz.
///
/// <para>
/// Reçete kısmı yalnız dondurulmuş tüketim planı ayarlarından en az biri kapalıyken uygulanır (spec
/// 0003, REST-341). Ayarlar açıkken satırın tüketimi satır eklenirken dondurulur ve kutudan buluta
/// taşınır; sonraki reçete/hammadde tanımı değişikliği stok sonucunu etkilemez. O durumda reddetmek
/// yalnız zarar verir: kontrol kiracı genelindedir ve ret kalıcıdır, kesintide merkezde yapılan tek bir
/// reçete düzenlemesi şubenin bütün senkron kuyruğunu süresiz durdururdu.
/// </para>
/// </summary>
public class ReplayCatalogGuard(IServiceProvider services, IDataFilter filter, ISettingProvider settings) : ITransientDependency
{
    public async Task EnsureCompatibleAsync(DateTime? version, DateTime occurredAt)
    {
        if (!version.HasValue) throw new BusinessException(SyncErrorCodes.ReplayCatalogMismatch);
        using (filter.Disable<ISoftDelete>())
        {
            if (await Changed<ProductCategory>(version.Value) || await Changed<Product>(version.Value) ||
                await Changed<ProductVariant>(version.Value) ||
                await Changed<ProductVariantPrice>(version.Value) || await Changed<ProductOrganizationUnit>(version.Value) ||
                await Changed<ProductComponent>(version.Value) || await Changed<ProductModifierGroupAssignment>(version.Value) ||
                await Changed<ModifierOption>(version.Value) || await Changed<ModifierGroup>(version.Value) ||
                await Changed<ModifierOptionOrganizationUnit>(version.Value) || await Changed<Menu>(version.Value) ||
                await Changed<MenuItem>(version.Value) || await Changed<Campaign>(version.Value) ||
                await Changed<Department>(version.Value) || await Changed<Restaurant.Order.Entities.Table>(version.Value))
                throw new BusinessException(SyncErrorCodes.ReplayCatalogMismatch).WithData("CatalogVersion", version.Value);
            if (!await AreConsumptionPlansFrozenAsync() &&
                (await Changed<Recipe>(occurredAt) || await Changed<RecipeVersion>(occurredAt) ||
                 await ConsumptionChanged(occurredAt)))
                throw new BusinessException(SyncErrorCodes.ReplayCatalogMismatch).WithData("OccurredAt", occurredAt);
        }
    }

    private async Task<bool> AreConsumptionPlansFrozenAsync()
        => await settings.GetAsync<bool>(InventorySettings.CaptureFrozenConsumptionPlans) &&
           await settings.GetAsync<bool>(InventorySettings.UseFrozenConsumptionPlans);

    /// <summary>
    /// Hammadde tanımında tüketim hesabını etkileyen değişiklik (birim dönüşümü) ya da yeni/silinmiş
    /// tanım. <c>LastModificationTime</c>'a bakılmaz: ABP stok kartı her değiştiğinde onu da
    /// ilerletir; her satış "tanım değişti" görünür ve şubenin sonraki siparişi kalıcı reddedilirdi
    /// (REST-341, spec 0003 CB-8).
    /// </summary>
    private async Task<bool> ConsumptionChanged(DateTime occurredAt)
        => await (await services.GetRequiredService<IRepository<IngredientDefinition, Guid>>().GetQueryableAsync())
            .AnyAsync(x => (x.ConsumptionChangedAt ?? x.CreationTime) > occurredAt || x.DeletionTime > occurredAt);

    private async Task<bool> Changed<T>(DateTime version) where T : FullAuditedAggregateRoot<Guid>
        => await (await services.GetRequiredService<IRepository<T, Guid>>().GetQueryableAsync())
            .AnyAsync(x => (x.LastModificationTime ?? x.CreationTime) > version || x.DeletionTime > version);
}
