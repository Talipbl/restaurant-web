using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Restaurant.Products.Dtos;
using Restaurant.Recipes.Dtos;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Tests;

/// <summary>
/// Kutu ile bulut host'unun MVC seçeneklerinin AYRIŞMAMASI gerektiğinin sözleşme testi.
///
/// <para>
/// İki host aynı React istemcisine ve aynı DTO'lara hizmet ediyor; seçeneklerin ayrışması
/// "aynı istek bulutta 200, kutuda 400" demek. Canlıda tam olarak bu oldu:
/// <c>SuppressImplicitRequiredAttributeForNonNullableReferenceTypes</c> yalnız
/// <c>WebModule</c>'de kayıtlıydı, kutuda değildi. Her iki proje de
/// <c>&lt;Nullable&gt;enable&lt;/Nullable&gt;</c> olduğu için non-nullable her referans tipi
/// query parametresi (<c>string Filter</c>, <c>List&lt;Guid&gt; CategoryIds</c>) örtük
/// <c>[Required]</c> sayıldı ve istemcinin göndermediği opsiyonel filtreler
/// <c>400 - The Filter field is required</c> ile düştü. POS ürün listesi, ürün yönetimi,
/// reçeteler ve stok ekranı kutuda hiç yüklenmiyordu.
/// </para>
///
/// <para>
/// Derleme bunu yakalamaz, modül grafiği de çözülür: hata yalnız istek fiilen bağlanırken
/// çıkar. Bu yüzden test seçeneği değil <b>etkisini</b> ölçüyor — model metadata'sının
/// gerçekten opsiyonel olduğunu.
/// </para>
/// </summary>
public class BranchBoxOptionalQueryBinding_Tests : BranchBoxIntegrationTestBase
{
    /// <summary>
    /// Asıl ölçüm: bağlayıcının gördüğü metadata. Seçeneğin kendisine bakmak niyeti doğrular,
    /// bu ise 400'ü üreten mekanizmayı doğrular.
    /// </summary>
    [Theory]
    [InlineData(typeof(GetProductListInput), nameof(GetProductListInput.Filter))]
    [InlineData(typeof(GetProductListInput), nameof(GetProductListInput.CategoryIds))]
    [InlineData(typeof(GetRecipeListDto), nameof(GetRecipeListDto.Filter))]
    public void Optional_Reference_Query_Parameters_Should_Not_Be_Implicitly_Required(
        Type inputType,
        string propertyName)
    {
        var metadataProvider = ServiceProvider.GetRequiredService<IModelMetadataProvider>();

        var property = metadataProvider
            .GetMetadataForType(inputType)
            .Properties
            .Single(x => x.PropertyName == propertyName);

        property.IsRequired.ShouldBeFalse(
            $"{inputType.Name}.{propertyName} örtük olarak zorunlu sayılıyor; " +
            "istemcinin göndermediği opsiyonel filtre 400 ile düşer.");
    }

    /// <summary>
    /// Seçeneğin kendisi: ayrışma bir daha sessizce geri gelmesin. Bulut tarafındaki eşi
    /// <c>WebModule.ConfigureServices</c>'tedir.
    /// </summary>
    [Fact]
    public void Box_Should_Suppress_Implicit_Required_Attribute_Like_Cloud_Host()
    {
        var mvcOptions = ServiceProvider.GetRequiredService<IOptions<MvcOptions>>().Value;

        mvcOptions.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes.ShouldBeTrue();
    }

    /// <summary>
    /// Uçtan uca: POS'un açılışta yaptığı çağrının kendisi. Filtre parametreleri gönderilmeden
    /// istek bağlanabilmeli — yetki sonucu ne olursa olsun, cevap <c>400</c> OLMAMALI.
    /// </summary>
    [Fact]
    public async Task Product_List_Should_Bind_Without_Optional_Filters()
    {
        await MarkIdentitySyncedAsync();

        var response = await Client.GetAsync("/api/products?sorting=name%20asc&skipCount=0&maxResultCount=50");

        response.StatusCode.ShouldNotBe(HttpStatusCode.BadRequest);
    }
}
