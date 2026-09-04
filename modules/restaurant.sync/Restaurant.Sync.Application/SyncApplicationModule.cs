using Restaurant.Devices;
using Volo.Abp.Application;
using Volo.Abp.Modularity;

namespace Restaurant.Sync;

[DependsOn(
    typeof(SyncApplicationContractsModule),
    typeof(AbpDddApplicationModule),
    // Kutunun kimliğini BranchBoxManager doğruluyor; senkron kendi kimlik mekanizmasını
    // kurmaz - ikinci bir doğrulama yolu, ikinci bir güvenlik açığı yüzeyi demektir.
    typeof(DevicesDomainModule)
)]
public class SyncApplicationModule : AbpModule
{
}
