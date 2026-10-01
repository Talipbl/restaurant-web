using System.IO;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging;
using Restaurant.BranchBox.Tests;
using Volo.Abp.AspNetCore.TestBase;

var contentRootPath = GetWebProjectContentRootPathHelper.Get("Restaurant.BranchBox.Tests.csproj");
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    ContentRootPath = contentRootPath,
    WebRootPath = Path.GetFullPath(Path.Combine(
        contentRootPath,
        "wwwroot"))
});

// Windows'taki varsayılan EventLog provider, test kullanıcısının yazma yetkisi olmadığı
// makinelerde gerçek uygulama hatasını örterek testleri düşürüyor. Test host'u yalnızca konsola
// yazar; üretim host'unun Windows Service/Event Log kompozisyonuna dokunmaz.
builder.Logging.ClearProviders();
builder.Logging.AddConsole();

// Kutu, yapılandırma eksikse açılışta patlar (bilinçli). Testte de gerçek yolu izliyoruz:
// kiracı ve şube sabit değerlerle veriliyor, istekten çözülmüyor.
builder.Configuration["BranchBox:TenantId"] = BranchBoxTestData.TenantId.ToString();
builder.Configuration["BranchBox:OrganizationUnitId"] = BranchBoxTestData.OrganizationUnitId.ToString();

// Bilerek ulaşılamaz bir bulut adresi: kutunun açılışı, health ve yerel satış yüzeyi buluta
// bağlanmayı gerektirmemelidir.
builder.Configuration["BranchBox:CloudAgent:CloudBaseUrl"] = "https://127.0.0.1:1";

// Testler ASLA gerçek bir veritabanına yazmamalı. Kutunun appsettings.json'ı test çıktısına
// kopyalandığı için buradaki bağlantı dizesi geliştirme veritabanını gösteriyordu; bir kez bu
// yüzden smoke testi geliştirme veritabanına satır yazdı. İki koruma birden:
// (1) sağlayıcı SQL Server olmaktan çıkarılıyor, (2) bağlantı dizesi bellek içi SQLite'a çevriliyor.
builder.Configuration["BranchBox:UseSqlServer"] = "false";
builder.Configuration["ConnectionStrings:Default"] = "Data Source=:memory:";

await builder.RunAbpModuleAsync<BranchBoxTestsModule>(applicationName: "Restaurant.BranchBox.Tests");

public partial class TestProgram
{
}
