using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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
/// Eski reçeteyle oluşan satışın tüketimi sessizce yeni reçeteyle hesaplanmaz.
///
/// <para>
/// Katalog (fiyat, KDV, ürün, menü, kampanya) kontrol edilmez: satırın satış anındaki değerleri
/// kutunun kaynak sonucundan alınır (bkz. <c>OrderManager.AddLineAsync</c>), kesintideki katalog
/// değişikliği sonucu etkilemez. Kontrol kiracı genelinde ve ret kalıcı olduğu için tek bir
/// düzenleme şubenin bütün senkron kuyruğunu süresiz durdururdu.
/// </para>
/// <para>
/// Reçete kontrolü yalnız dondurulmuş tüketim planı ayarlarından en az biri kapalıyken uygulanır.
/// Ayarlar açıkken satırın tüketimi satır eklenirken dondurulur ve kutudan buluta taşınır.
/// </para>
/// </summary>
public class ReplayCatalogGuard(IServiceProvider services, IDataFilter filter, ISettingProvider settings) : ITransientDependency
{
    public async Task EnsureCompatibleAsync(DateTime occurredAt)
    {
        using (filter.Disable<ISoftDelete>())
        {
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
    /// ilerletir; her satış "tanım değişti" görünür ve şubenin sonraki siparişi kalıcı reddedilirdi.
    /// </summary>
    private async Task<bool> ConsumptionChanged(DateTime occurredAt)
        => await (await services.GetRequiredService<IRepository<IngredientDefinition, Guid>>().GetQueryableAsync())
            .AnyAsync(x => (x.ConsumptionChangedAt ?? x.CreationTime) > occurredAt || x.DeletionTime > occurredAt);

    private async Task<bool> Changed<T>(DateTime version) where T : FullAuditedAggregateRoot<Guid>
        => await (await services.GetRequiredService<IRepository<T, Guid>>().GetQueryableAsync())
            .AnyAsync(x => (x.LastModificationTime ?? x.CreationTime) > version || x.DeletionTime > version);
}
