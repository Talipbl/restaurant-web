using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Services;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Web.Settings;

public class InventorySettingGroupViewComponent : AbpViewComponent
{
    protected IInventorySettingsAppService InventorySettingsAppService { get; }

    public InventorySettingGroupViewComponent(IInventorySettingsAppService inventorySettingsAppService)
    {
        InventorySettingsAppService = inventorySettingsAppService;
    }

    public virtual async Task<IViewComponentResult> InvokeAsync()
    {
        var settings = await InventorySettingsAppService.GetAsync();
        return View("~/Pages/SettingManagement/Components/InventorySettingGroup/Default.cshtml", settings);
    }
}
