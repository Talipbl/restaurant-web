using System.Globalization;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Restaurant.Products.Dtos;
using Restaurant.Products.Permissions;
using Restaurant.Products.Settings;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;

namespace Restaurant.Products.Services
{
    public class ProductSettingsAppService : AppService, IProductSettingsAppService
    {
        private readonly ISettingManager _settingManager;

        public ProductSettingsAppService(ISettingManager settingManager)
        {
            _settingManager = settingManager;
        }

        [Authorize(Policy = ProductPermissions.Settings.Manage)]
        public async Task<ProductSettingsDto> GetAsync()
        {
            return new ProductSettingsDto
            {
                MinimumProfitMarginPercentage = await SettingProvider.GetAsync<decimal>(ProductSettings.MinimumProfitMarginPercentage),
                DefaultCurrency = await SettingProvider.GetOrNullAsync(ProductSettings.DefaultCurrency) ?? "TRY",
                DefaultTaxRatePercentage = await SettingProvider.GetAsync<decimal>(ProductSettings.DefaultTaxRatePercentage)
            };
        }

        [Authorize(Policy = ProductPermissions.Settings.Manage)]
        public async Task UpdateAsync(UpdateProductSettingsDto input)
        {
            await _settingManager.SetForCurrentTenantAsync(
                ProductSettings.MinimumProfitMarginPercentage,
                input.MinimumProfitMarginPercentage.ToString(CultureInfo.InvariantCulture));

            await _settingManager.SetForCurrentTenantAsync(
                ProductSettings.DefaultCurrency,
                input.DefaultCurrency);

            await _settingManager.SetForCurrentTenantAsync(
                ProductSettings.DefaultTaxRatePercentage,
                input.DefaultTaxRatePercentage.ToString(CultureInfo.InvariantCulture));
        }
    }
}
