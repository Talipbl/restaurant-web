using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Products.Entities;
using Restaurant.Inventory.Entities;
using Restaurant.Recipes;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Sync.Replay;

/// <summary>Eski katalogla oluşan satış sessizce yeni fiyat/reçeteyle uygulanmaz.</summary>
public class ReplayCatalogGuard(IServiceProvider services, IDataFilter filter) : ITransientDependency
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
            if (await Changed<Recipe>(occurredAt) || await Changed<RecipeVersion>(occurredAt) ||
                await Changed<IngredientDefinition>(occurredAt))
                throw new BusinessException(SyncErrorCodes.ReplayCatalogMismatch).WithData("OccurredAt", occurredAt);
        }
    }

    private async Task<bool> Changed<T>(DateTime version) where T : FullAuditedAggregateRoot<Guid>
        => await (await services.GetRequiredService<IRepository<T, Guid>>().GetQueryableAsync())
            .AnyAsync(x => (x.LastModificationTime ?? x.CreationTime) > version || x.DeletionTime > version);
}
