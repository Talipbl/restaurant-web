using System.Globalization;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Dtos.InventorySettingsDtos;
using Restaurant.Inventory.Permissions;
using Restaurant.Inventory.Settings;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;

namespace Restaurant.Inventory.Services
{
    public class InventorySettingsAppService : AppService, IInventorySettingsAppService
    {
        private readonly ISettingManager _settingManager;

        public InventorySettingsAppService(ISettingManager settingManager)
        {
            _settingManager = settingManager;
        }

        [Authorize(Policy = InventoryPermissions.Settings.Manage)]
        public async Task<InventorySettingsDto> GetAsync()
        {
            return new InventorySettingsDto
            {
                AllowNegativeStock = await SettingProvider.GetAsync<bool>(InventorySettings.AllowNegativeStock),
                DefaultWasteRate = await SettingProvider.GetAsync<decimal>(InventorySettings.DefaultWasteRate),
                RejectSaleWithoutRecipe = await SettingProvider.GetAsync<bool>(InventorySettings.RejectSaleWithoutRecipe),
                PriceDeviationWarningThreshold = await SettingProvider.GetAsync<decimal>(InventorySettings.PriceDeviationWarningThreshold),
                ConsumptionLookbackDays = await SettingProvider.GetAsync<int>(InventorySettings.ConsumptionLookbackDays),
                SafetyStockDays = await SettingProvider.GetAsync<int>(InventorySettings.SafetyStockDays),
                DefaultLeadTimeDays = await SettingProvider.GetAsync<int>(InventorySettings.DefaultLeadTimeDays),
                ExpirationWarningDays = await SettingProvider.GetAsync<int>(InventorySettings.ExpirationWarningDays)
            };
        }

        [Authorize(Policy = InventoryPermissions.Settings.Manage)]
        public async Task UpdateAsync(UpdateInventorySettingsDto input)
        {
            await _settingManager.SetForCurrentTenantAsync(
                InventorySettings.AllowNegativeStock,
                input.AllowNegativeStock.ToString());

            await _settingManager.SetForCurrentTenantAsync(
                InventorySettings.DefaultWasteRate,
                input.DefaultWasteRate.ToString(CultureInfo.InvariantCulture));

            await _settingManager.SetForCurrentTenantAsync(
                InventorySettings.RejectSaleWithoutRecipe,
                input.RejectSaleWithoutRecipe.ToString());

            await _settingManager.SetForCurrentTenantAsync(
                InventorySettings.PriceDeviationWarningThreshold,
                input.PriceDeviationWarningThreshold.ToString(CultureInfo.InvariantCulture));

            await _settingManager.SetForCurrentTenantAsync(
                InventorySettings.ConsumptionLookbackDays,
                input.ConsumptionLookbackDays.ToString(CultureInfo.InvariantCulture));

            await _settingManager.SetForCurrentTenantAsync(
                InventorySettings.SafetyStockDays,
                input.SafetyStockDays.ToString(CultureInfo.InvariantCulture));

            await _settingManager.SetForCurrentTenantAsync(
                InventorySettings.DefaultLeadTimeDays,
                input.DefaultLeadTimeDays.ToString(CultureInfo.InvariantCulture));

            await _settingManager.SetForCurrentTenantAsync(
                InventorySettings.ExpirationWarningDays,
                input.ExpirationWarningDays.ToString(CultureInfo.InvariantCulture));
        }
    }
}
