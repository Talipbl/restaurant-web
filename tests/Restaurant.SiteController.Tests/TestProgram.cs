using Microsoft.AspNetCore.Builder;
using Restaurant.SiteController.Tests;
using Volo.Abp.AspNetCore.TestBase;

var builder = WebApplication.CreateBuilder();
builder.Environment.ContentRootPath = GetWebProjectContentRootPathHelper.Get("Restaurant.SiteController.Tests.csproj");

// Kutu, yapılandırma eksikse açılışta patlar (bilinçli). Testte de gerçek yolu izliyoruz:
// kiracı ve şube sabit değerlerle veriliyor, istekten çözülmüyor.
builder.Configuration["SiteController:TenantId"] = SiteControllerTestData.TenantId.ToString();
builder.Configuration["SiteController:OrganizationUnitId"] = SiteControllerTestData.OrganizationUnitId.ToString();

// Testler ASLA gerçek bir veritabanına yazmamalı. Kutunun appsettings.json'ı test çıktısına
// kopyalandığı için buradaki bağlantı dizesi geliştirme veritabanını gösteriyordu; bir kez bu
// yüzden smoke testi geliştirme veritabanına satır yazdı. İki koruma birden:
// (1) sağlayıcı SQL Server olmaktan çıkarılıyor, (2) bağlantı dizesi bellek içi SQLite'a çevriliyor.
builder.Configuration["SiteController:UseSqlServer"] = "false";
builder.Configuration["ConnectionStrings:Default"] = "Data Source=:memory:";

await builder.RunAbpModuleAsync<SiteControllerTestsModule>(applicationName: "Restaurant.SiteController.Tests");

public partial class TestProgram
{
}
