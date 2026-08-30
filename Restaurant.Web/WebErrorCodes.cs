namespace Restaurant.Web;

public static class WebErrorCodes
{
    public const string TenantInvalidSlugFormat = "Web:Tenant:InvalidSlugFormat";
    public const string TenantReservedSlug = "Web:Tenant:ReservedSlug";

    /// <summary>bkz. REST-268 - kiracının admin kullanıcısı bulunamadı; davet e-postası gönderilemez.</summary>
    public const string TenantAdminUserNotFound = "Web:Tenant:AdminUserNotFound";
}
