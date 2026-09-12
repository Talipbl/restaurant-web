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

        /// <summary>
        /// bkz. REST-321 - hazırlanmış ama tamamlanmamış geçişi iptal etme.
        ///
        /// <para>
        /// <see cref="Activate"/>'ten AYRI ve bilinçli olarak <b>daha geniş</b> dağıtılır: geçişi
        /// host teknik arızada, kiracı fikir değişikliğinde iptal eder. Dükkânın kilitli kalma
        /// süresi ancak iki tarafın da çıkışı varsa kısalır — aksi hâlde tek çıkış veritabanına
        /// elle müdahaledir.
        /// </para>
        /// </summary>
        public const string AbortCutover = Default + ".AbortCutover";

        /// <summary>
        /// bkz. REST-321 - AKTİF kutunun kimliğini acil yoldan iptal etme. <see cref="Revoke"/>'tan
        /// ayrı: normal iptal aktive edilmemiş kutuyu kapatır, bu ise şubeyi kurtarma bekler hâle
        /// getirir ve kutu bir süre daha satmaya devam edebilir.
        /// </summary>
        public const string EmergencyRevoke = Default + ".EmergencyRevoke";

        /// <summary>
        /// bkz. REST-321 - kurtarmayı tamamlama; şubenin bulut yazmasını yeniden açar. Acil
        /// iptalden ayrı tutuluyor çünkü "kutu gerçekten durdu mu" sorusunun cevabı otomatik
        /// verilemez.
        /// </summary>
        public const string CompleteRecovery = Default + ".CompleteRecovery";
    }
}
