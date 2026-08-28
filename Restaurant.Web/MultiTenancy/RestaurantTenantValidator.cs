using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Restaurant.Shared.MultiTenancy;
using Volo.Abp;
using Volo.Abp.TenantManagement;

namespace Restaurant.Web.MultiTenancy;

public class RestaurantTenantValidator : AbpTenantValidator
{
    private readonly IConfiguration _configuration;

    public RestaurantTenantValidator(ITenantRepository tenantRepository, IConfiguration configuration)
        : base(tenantRepository)
    {
        _configuration = configuration;
    }

    public override async Task ValidateAsync(Tenant tenant)
    {
        if (!TenantSlugGenerator.IsValidFormat(tenant.Name))
        {
            throw new BusinessException(WebErrorCodes.TenantInvalidSlugFormat)
                .WithData("Slug", tenant.Name)
                .WithData("MinLength", TenantSlugGenerator.MinLength)
                .WithData("MaxLength", TenantSlugGenerator.MaxLength);
        }

        var additionalReservedSlugs = _configuration.GetSection("App:ReservedTenantSlugs").Get<string[]>();
        if (TenantSlugGenerator.IsReserved(tenant.Name, additionalReservedSlugs))
        {
            throw new BusinessException(WebErrorCodes.TenantReservedSlug)
                .WithData("Slug", tenant.Name);
        }

        await base.ValidateAsync(tenant);
    }
}
