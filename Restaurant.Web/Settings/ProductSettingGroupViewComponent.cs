using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Products.Services;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Web.Settings;

public class ProductSettingGroupViewComponent : AbpViewComponent
{
    protected IProductSettingsAppService ProductSettingsAppService { get; }

    public ProductSettingGroupViewComponent(IProductSettingsAppService productSettingsAppService)
    {
        ProductSettingsAppService = productSettingsAppService;
    }

    public virtual async Task<IViewComponentResult> InvokeAsync()
    {
        var settings = await ProductSettingsAppService.GetAsync();
        return View("~/Pages/SettingManagement/Components/ProductSettingGroup/Default.cshtml", settings);
    }
}
