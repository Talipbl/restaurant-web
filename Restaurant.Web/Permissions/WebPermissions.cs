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
}
