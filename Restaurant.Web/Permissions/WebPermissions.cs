namespace Restaurant.Web.Permissions;

public static class WebPermissions
{
    public const string GroupName = "Web";

    /// <summary>bkz. REST-265 sonrası - kiracıların kota kullanımını (şube/kullanıcı/ürün) görüntüleme.
    /// Host-only: kiracının kendi kotasını görmesi ayrı bir iş, bu izin kiracılar ARASI görünüm içindir
    /// (bkz. SharedPermissions.TenantDomains İLE AYNI MultiTenancySides.Host deseni).</summary>
    public static class TenantQuotas
    {
        public const string Default = GroupName + ".TenantQuotas";
    }

    /// <summary>
    /// bkz. REST-268 - kiracının ilk giriş davetini yeniden üretme/gönderme. Host-only:
    /// bu izin bir kiracıya verilebilseydi, o kiracı kendi hesabına sınırsız yeni giriş linki
    /// üretebilirdi.
    /// </summary>
    public static class Tenants
    {
        public const string ManageInvite = GroupName + ".Tenants.ManageInvite";
    }
}
