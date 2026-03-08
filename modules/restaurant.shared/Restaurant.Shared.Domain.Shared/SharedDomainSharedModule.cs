using Volo.Abp.Modularity;
using Volo.Abp.Domain;
using Volo.Abp.Validation;
using Volo.Abp.VirtualFileSystem;
using Volo.Abp.Localization.ExceptionHandling;
using Volo.Abp.Localization;
using Restaurant.Shared.Localization;
using Volo.Abp.Validation.Localization;

namespace Restaurant.Shared;

[DependsOn(
    typeof(AbpValidationModule),
    typeof(AbpDddDomainSharedModule)
)]
public class SharedDomainSharedModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<AbpVirtualFileSystemOptions>(options =>
        {
            options.FileSets.AddEmbedded<SharedDomainSharedModule >();
        });

        Configure<AbpLocalizationOptions>(options =>
        {
            options.Resources
                .Add<SharedResource >("en")
                .AddBaseTypes(typeof(AbpValidationResource))
                .AddVirtualJson("/Localization/Shared");
        });

        Configure<AbpExceptionLocalizationOptions>(options =>
        {
            options.MapCodeNamespace("Shared", typeof(SharedResource));
        });
    }
}
