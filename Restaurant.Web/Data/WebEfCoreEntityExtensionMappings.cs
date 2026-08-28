using Volo.Abp.ObjectExtending;
using Volo.Abp.TenantManagement;
using Volo.Abp.Threading;

namespace Restaurant.Web.Data;

public static class WebEfCoreEntityExtensionMappings
{
    private static readonly OneTimeRunner OneTimeRunner = new OneTimeRunner();

    public static void Configure()
    {
        WebGlobalFeatureConfigurator.Configure();
        WebModuleExtensionConfigurator.Configure();

        OneTimeRunner.Run(() =>
        {
            // Tenant.DisplayName extra property'sinin AbpTenants tablosundaki karşılığı.
            ObjectExtensionManager.Instance
                .MapEfCoreProperty<Tenant, string>(
                    "DisplayName",
                    (entityBuilder, propertyBuilder) =>
                    {
                        propertyBuilder.HasMaxLength(TenantConsts.MaxNameLength);
                    }
                );
        });
    }
}
