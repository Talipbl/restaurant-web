using System.Threading.Tasks;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using Shouldly;
using Xunit;

namespace Restaurant.Products.Tests.ApplicationServices;

public class ProductSettingsAppService_Tests : ProductIntegrationTestBase
{
    private readonly IProductSettingsAppService _productSettingsAppService;

    public ProductSettingsAppService_Tests()
    {
        _productSettingsAppService = GetRequiredService<IProductSettingsAppService>();
    }

    [Fact]
    public async Task Should_Return_Default_Settings()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var settings = await _productSettingsAppService.GetAsync();

            settings.MinimumProfitMarginPercentage.ShouldBe(20m);
            settings.DefaultCurrency.ShouldBe("TRY");
        });
    }

    [Fact]
    public async Task Should_Update_Settings_And_Persist_For_Current_Tenant()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _productSettingsAppService.UpdateAsync(new UpdateProductSettingsDto
            {
                MinimumProfitMarginPercentage = 15m,
                DefaultCurrency = "USD"
            });
        });

        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var settings = await _productSettingsAppService.GetAsync();

                settings.MinimumProfitMarginPercentage.ShouldBe(15m);
                settings.DefaultCurrency.ShouldBe("USD");
            });
        }
        finally
        {
            // Diğer testlerin varsayılan değerlere güvenmesi nedeniyle geri alınıyor
            // (bu testler aynı test host'unu/DB'yi paylaşıyor).
            await WithUnitOfWorkAsync(async () =>
            {
                await _productSettingsAppService.UpdateAsync(new UpdateProductSettingsDto
                {
                    MinimumProfitMarginPercentage = 20m,
                    DefaultCurrency = "TRY"
                });
            });
        }
    }
}
