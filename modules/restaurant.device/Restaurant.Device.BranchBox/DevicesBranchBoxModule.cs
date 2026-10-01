using Volo.Abp.Domain;
using Volo.Abp.Json;
using Volo.Abp.Modularity;

namespace Restaurant.Devices;

/// <summary>
/// bkz. REST-310 - cihaz kuyruğunun ÇALIŞMA ZAMANI katmanı: adaptör sözleşmeleri, adaptör
/// çözümleme, tekrar politikası ve komutları fiilen çalıştıran worker.
///
/// Ayrı bir proje olmasının sebebi <c>Restaurant.Shared.BranchBox.HttpApi</c> ile aynıdır:
/// bu kod YALNIZCA şube kutusunun sürecinde anlamlıdır. Bulut host'u cihaz sürmez; kuyruk
/// tablosu bulut veritabanında boş kalır (bkz. ADR.md → Cihaz ve komut tablolarının yeri).
/// Buluta bu modülü referanslatmak, bulutta hiç çalışmayacak bir worker'ı ayağa kaldırma
/// riskini bedava satın almak olurdu.
///
/// Adaptörlerin SOMUT sürücüleri burada DEĞİL, kutu host'unda kaydedilir: hangi cihazın
/// takılı olduğu dağıtım kararıdır, modül kararı değil.
/// </summary>
[DependsOn(
    typeof(DevicesDomainModule),
    typeof(AbpDddDomainModule),
    typeof(AbpJsonModule)
)]
public class DevicesBranchBoxModule : AbpModule
{
}
