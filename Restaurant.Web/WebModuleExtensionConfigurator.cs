using System.ComponentModel.DataAnnotations;
using Volo.Abp.Identity;
using Volo.Abp.ObjectExtending;
using Volo.Abp.TenantManagement;
using Volo.Abp.TenantManagement.Web.Pages.TenantManagement.Tenants;
using Volo.Abp.Threading;

namespace Restaurant.Web;

public static class WebModuleExtensionConfigurator
{
    private static readonly OneTimeRunner OneTimeRunner = new OneTimeRunner();

    public static void Configure()
    {
        OneTimeRunner.Run(() =>
        {
            ConfigureExistingProperties();
            ConfigureExtraProperties();
        });
    }

    private static void ConfigureExistingProperties()
    {
        /* You can change max lengths for properties of the
         * entities defined in the modules used by your application.
         *
         * Example: Change user and role name max lengths

           AbpUserConsts.MaxNameLength = 99;
           IdentityRoleConsts.MaxNameLength = 99;

         * Notice: It is not suggested to change property lengths
         * unless you really need it. Go with the standard values wherever possible.
         *
         * If you are using EF Core, you will need to run the add-migration command after your changes.
         */
    }

    private static void ConfigureExtraProperties()
    {
        void AddDisplayNameProperty<TObject>()
        {
            ObjectExtensionManager.Instance.AddOrUpdate<TObject>(options =>
            {
                options.AddOrUpdateProperty<string>("DisplayName", property =>
                {
                    property.Attributes.Add(new RequiredAttribute());
                    property.Attributes.Add(new StringLengthAttribute(TenantConsts.MaxNameLength));
                });
            });
        }

        AddDisplayNameProperty<Tenant>();
        AddDisplayNameProperty<TenantDto>();
        AddDisplayNameProperty<TenantCreateDto>();
        AddDisplayNameProperty<TenantUpdateDto>();
        AddDisplayNameProperty<CreateModalModel.TenantInfoModel>();
        AddDisplayNameProperty<EditModalModel.TenantInfoModel>();
    }
}
