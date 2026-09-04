using Volo.Abp.Reflection;

namespace Restaurant.Shared.Permissions;

public class SharedPermissions
{
    public const string GroupName = "Shared";

    public static class OrganizationUnits
    {
        public const string Default = GroupName + ".OrganizationUnits";
        public const string View = Default + ".View";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
        public const string ManageUsers = Default + ".ManageUsers";
        public const string ViewAll = Default + ".ViewAll"; // Admin: Tüm OU'ları görebilir
    }

    public static class BusinessDay
    {
        public const string Default = GroupName + ".BusinessDay";
        public const string View = Default + ".View";
        public const string Open = Default + ".Open";
        public const string Close = Default + ".Close";
        public const string ManageSettings = Default + ".ManageSettings";
    }

    public static class CashSessions
    {
        public const string Default = GroupName + ".CashSessions";
        public const string View = Default + ".View";
        public const string Open = Default + ".Open";
        public const string Close = Default + ".Close";
        public const string RecordMovement = Default + ".RecordMovement";
    }

    /// <summary> gün sonu (Z) raporu.</summary>
    public static class DayEndReports
    {
        public const string Default = GroupName + ".DayEndReports";
        public const string View = Default + ".View";
        public const string Regenerate = Default + ".Regenerate";
    }

    /// <summary> günlük satış raporu (varyant/departman/kategori/servis tipi/kanal/modifier kırılımı).</summary>
    public static class SalesReport
    {
        public const string Default = GroupName + ".SalesReport";
        public const string View = Default + ".View";

        /// <summary>bkz. REST-224 - saatlik satış yoğunluğu (gün×saat ısı haritası).</summary>
        public const string ViewDensity = Default + ".ViewDensity";
    }

    /// <summary> mutfak hazırlık süresi raporu (FiredAt/ReadyAt/DeliveredAt kırılımı).</summary>
    public static class KitchenPerformance
    {
        public const string Default = GroupName + ".KitchenPerformance";
        public const string View = Default + ".View";
    }

    /// <summary> şube bazlı hareketsizlik kilidi süresi. Okuma (GetSettingsAsync) izin GEREKTİRMEZ - her oturum açmış kullanıcı kendi şubesinin kilit süresini bilmeli (frontend'in otomatik kilit zamanlayıcısı için).</summary>
    public static class SessionLock
    {
        public const string Default = GroupName + ".SessionLock";
        public const string ManageSettings = Default + ".ManageSettings";

        /// <summary> kilitleme/açma/başarısız PIN denemesi denetim kaydını sorgulama.</summary>
        public const string ViewAuditLog = Default + ".ViewAuditLog";
    }

    /// <summary>
    /// Kullanıcı hesabı yönetimi. ABP'nin kendi AbpIdentity.Users.* izinlerinden AYRIDIR ve onun
    /// yerini almaz - bu izin yalnızca şube (OU) kapsamlı parola sıfırlama için tanımlanmıştır.
    /// </summary>
    public static class Users
    {
        public const string Default = GroupName + ".Users";

        /// <summary>
        /// Başka bir kullanıcının parolasını mevcut parolayı bilmeden belirleme. Kapsam:
        /// OrganizationUnits.ViewAll izni YOKSA yalnızca çağıranla ORTAK şubede olan kullanıcılar.
        /// </summary>
        public const string ResetPassword = Default + ".ResetPassword";
    }

    public static class TenantDomains
    {
        public const string Default = GroupName + ".TenantDomains";
        public const string Create = Default + ".Create";
        public const string Delete = Default + ".Delete";
    }

    /// <summary>bkz. REST-272 - kiracının kendi işletme profili.</summary>
    public static class TenantProfiles
    {
        public const string Default = GroupName + ".TenantProfiles";
        public const string Manage = Default + ".Manage";

        /// <summary>Host tarafı: tüm kiracıların profillerini görüntüleme. Hiçbir kiracıya verilemez.</summary>
        public const string ViewAll = Default + ".ViewAll";
    }

    /// <summary>bkz. REST-281 - şube kutusu kayıt defteri ve sağlık görünümü.</summary>
    public static class SiteControllers
    {
        public const string Default = GroupName + ".SiteControllers";
        public const string Create = Default + ".Create";
        public const string Update = Default + ".Update";

        /// <summary>Enrollment token üretme ve sır rotasyonu - kutuyu sahada provizyonlama yetkisi.</summary>
        public const string ManageCredentials = Default + ".ManageCredentials";

        /// <summary>Kutu kimliğini iptal etme. Şubenin buluta bağlanmasını kestiği için ayrı yetkidir.</summary>
        public const string Revoke = Default + ".Revoke";
    }

    public static string[] GetAll()
    {
        return ReflectionHelper.GetPublicConstantsRecursively(typeof(SharedPermissions));
    }
}
