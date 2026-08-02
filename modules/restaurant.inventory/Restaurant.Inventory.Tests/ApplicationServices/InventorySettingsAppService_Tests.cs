using System.Threading.Tasks;
using Restaurant.Inventory.Dtos;
using Restaurant.Inventory.Services;
using Shouldly;
using Xunit;

namespace Restaurant.Inventory.Tests.ApplicationServices;

public class InventorySettingsAppService_Tests : InventoryIntegrationTestBase
{
    private readonly IInventorySettingsAppService _inventorySettingsAppService;

    public InventorySettingsAppService_Tests()
    {
        _inventorySettingsAppService = GetRequiredService<IInventorySettingsAppService>();
    }

    [Fact]
    public async Task Should_Return_Default_Settings()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var settings = await _inventorySettingsAppService.GetAsync();

            settings.AllowNegativeStock.ShouldBeFalse();
            settings.DefaultWasteRate.ShouldBe(0m);
        });
    }

    [Fact]
    public async Task Should_Update_Settings_And_Persist_For_Current_Tenant()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _inventorySettingsAppService.UpdateAsync(new UpdateInventorySettingsDto
            {
                AllowNegativeStock = true,
                DefaultWasteRate = 7.5m
            });
        });

        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var settings = await _inventorySettingsAppService.GetAsync();

                settings.AllowNegativeStock.ShouldBeTrue();
                settings.DefaultWasteRate.ShouldBe(7.5m);
            });
        }
        finally
        {
            // Diğer testlerin varsayılan değerlere güvenmesi nedeniyle geri alınıyor
            // (bu testler aynı test host'unu/DB'yi paylaşıyor).
            await WithUnitOfWorkAsync(async () =>
            {
                await _inventorySettingsAppService.UpdateAsync(new UpdateInventorySettingsDto
                {
                    AllowNegativeStock = false,
                    DefaultWasteRate = 0m
                });
            });
        }
    }
}
