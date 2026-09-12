namespace Restaurant.Devices.Permissions;

/// <summary>bkz. REST-281 - şube kutusu ve cihaz yönetimi izinleri.</summary>
public static class DevicesPermissions
{
    public const string GroupName = "Devices";

    public static class BranchBoxes
    {
        public const string Default = GroupName + ".BranchBoxes";
        public const string Create = Default + ".Create";
        public const string Update = Default + ".Update";

        /// <summary>Provizyon token'ı üretme ve kimlik sırrını döndürme.</summary>
        public const string ManageCredentials = Default + ".ManageCredentials";

        /// <summary>Kutunun kimliğini iptal etme; ayrı tutuluyor çünkü şubeyi çevrimdışı bırakır.</summary>
        public const string Revoke = Default + ".Revoke";

        /// <summary>
        /// bkz. REST-319 - şubenin yazma otoritesini kutuya devretme. <see cref="Revoke"/> ile
        /// aynı ağırlıkta ve ondan ayrı: kutu kaydını düzenleyebilen herkes şubenin nerede
        /// yazdığını değiştirebilmemeli.
        /// </summary>
        public const string Activate = Default + ".Activate";
    }
}
