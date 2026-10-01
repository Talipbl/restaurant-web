using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.InventorySettingsDtos;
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
            settings.ConsumptionLookbackDays.ShouldBe(30);
            settings.SafetyStockDays.ShouldBe(3);
            settings.DefaultLeadTimeDays.ShouldBe(7);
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
                DefaultWasteRate = 7.5m,
                ConsumptionLookbackDays = 45,
                SafetyStockDays = 5,
                DefaultLeadTimeDays = 10
            });
        });

        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var settings = await _inventorySettingsAppService.GetAsync();

                settings.AllowNegativeStock.ShouldBeTrue();
                settings.DefaultWasteRate.ShouldBe(7.5m);
                settings.ConsumptionLookbackDays.ShouldBe(45);
                settings.SafetyStockDays.ShouldBe(5);
                settings.DefaultLeadTimeDays.ShouldBe(10);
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
                    DefaultWasteRate = 0m,
                    ConsumptionLookbackDays = 30,
                    SafetyStockDays = 3,
                    DefaultLeadTimeDays = 7
                });
            });
        }
    }
}
