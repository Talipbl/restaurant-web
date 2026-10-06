using Volo.Abp.Domain;
using Volo.Abp.Json;
using Volo.Abp.Modularity;

namespace Restaurant.Devices;

/// <summary>
/// Cihaz kuyruğunun ÇALIŞMA ZAMANI katmanı: adaptör sözleşmeleri, adaptör çözümleme, tekrar
/// politikası ve komutları fiilen çalıştıran worker.
///
/// Ayrı proje olmasının sebebi <c>Restaurant.Shared.BranchBox.HttpApi</c> ile aynıdır: bu kod
/// YALNIZCA şube kutusunun sürecinde anlamlıdır. Bulut cihaz sürmez ve kuyruk tablosu bulutta boş
/// kalır (bkz. ADR.md → Cihaz ve komut tablolarının yeri); modülü buluta eklemek orada hiç
/// çalışmayacak bir worker'ı ayağa kaldırırdı.
///
/// Adaptörlerin SOMUT sürücüleri kutu host'unda kaydedilir: hangi cihazın takılı olduğu dağıtım kararıdır.
/// </summary>
[DependsOn(
    typeof(DevicesDomainModule),
    typeof(AbpDddDomainModule),
    typeof(AbpJsonModule)
)]
public class DevicesBranchBoxModule : AbpModule
{
}
