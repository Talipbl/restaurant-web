using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Modularity;

namespace Restaurant.Recipes;

/// <summary>
/// Recipe modülünün şube kutusunda sunulabilen HTTP yüzeyi: reçetelerin, sürümlerinin ve
/// maliyetlerinin OKUNMASI.
///
/// <para>
/// Neden ayrı bir proje (REST-325): reçete bulut otoritesindedir. Kutuda bir reçete
/// değiştirilseydi bu değişiklik buluta hiç gitmez (uçların <c>[SyncCommand]</c>'i yok), üstelik
/// aynı satışın tüketim hesabı iki tarafta farklı çıkardı — replay karşılaştırması da bunu
/// <c>ReplayResultMismatch</c> ile kalıcı olarak reddederdi.
/// </para>
///
/// <para>
/// <b>Bu projeye controller eklemek, o uç noktayı ŞUBE LAN'INA AÇMAK demektir.</b> Yönetim uç
/// noktaları <c>Restaurant.Recipe.HttpApi</c>'de kalır.
/// </para>
/// </summary>
[DependsOn(
    typeof(RecipeApplicationContractsModule),
    typeof(AbpAspNetCoreMvcModule)
)]
public class RecipeBranchBoxHttpApiModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<IMvcBuilder>(options =>
        {
            options.AddApplicationPartIfNotExists(typeof(RecipeBranchBoxHttpApiModule).Assembly);
        });
    }
}
