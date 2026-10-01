using System.Net;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Tests;

/// <summary>
/// bkz. REST-297 - kod yazılmadan da geçerli olan iki kabul kriterini BAĞLAYAN testler.
///
/// <para>
/// Kutu bugün zaten tenant resolver zinciri taşımıyor ve kendi Data Protection anahtarlarını
/// kullanıyor; yani iki kriter de fiilen karşılanıyordu ama hiçbir test onları tutmuyordu.
/// Test yoksa garanti de yok: birisi ileride kutuya <c>UseMultiTenancy()</c> eklediğinde ya da
/// anahtarları bulutla paylaştırdığında hiçbir şey kırılmaz, sızıntı sessizce açılır.
/// </para>
/// </summary>
public class BranchBoxTenantAndCookieIsolation_Tests : BranchBoxIntegrationTestBase
{
    private const string BootstrapPath = "/api/abp/application-configuration";
    private const string ProtectedPath = "/api/shared/business-days/current";

    /// <summary>
    /// <c>?__tenant=</c> kutuda kiracıyı DEĞİŞTİREMEZ. Bulutta bu parametre bir kez sızıntı
    /// üretmişti (REST-245); kutuda karşılığı hiç oluşmasın diye resolver zinciri yok ve kiracı
    /// yapılandırmadan sabitleniyor.
    /// </summary>
    [Fact]
    public async Task Tenant_Query_String_Should_Not_Change_The_Pinned_Tenant()
    {
        var foreignTenantId = Guid.NewGuid();

        var response = await Client.GetAsync($"{BootstrapPath}?__tenant={foreignTenantId}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var body = await response.Content.ReadAsStringAsync();

        // Yabancı kiracı kimliği yanıtta hiçbir biçimde görünmemeli.
        body.ShouldNotContain(foreignTenantId.ToString());
    }

    /// <summary>
    /// Kutu, kendi vermediği bir çerezi kabul etmez. Bulut çerezi kutuda çözülemez çünkü Data
    /// Protection anahtarları kutuya özeldir (bkz. REST-317, <c>identity/keys</c>) ve çerez adı
    /// da ayrıdır.
    ///
    /// Test bunu yaklaşık olarak kanıtlıyor: kutunun çerez ADIYLA ama başka bir anahtarla
    /// üretilmiş (burada: rastgele) bir değer gönderiliyor ve istek kimliksiz sayılıyor.
    /// Gerçek bir bulut çerezi üretmek ikinci bir host ayağa kaldırmayı gerektirirdi; kritik
    /// olan davranış aynı: kutunun çözemediği çerez oturum açmaz.
    ///
    /// Doğrulama KİMLİK üzerinden yapılıyor, yetki üzerinden değil: test host'u
    /// <c>AddAlwaysAllowAuthorization()</c> kullandığı için korumalı bir uca bakmak yanıltıcı
    /// olurdu — yetkilendirme zaten atlanıyor. Bootstrap yanıtındaki
    /// <c>currentUser.isAuthenticated</c> ise gerçek çerez çözümlemesinin sonucudur.
    /// </summary>
    [Fact]
    public async Task Foreign_Cookie_Should_Not_Authenticate_On_The_Box()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, BootstrapPath);
        request.Headers.Add(
            "Cookie",
            $".Restaurant.BranchBox.Identity={Convert.ToBase64String(Guid.NewGuid().ToByteArray())}");

        var response = await Client.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var body = await response.Content.ReadAsStringAsync();

        body.ShouldContain("\"isAuthenticated\":false");
    }
}
