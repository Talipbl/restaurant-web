namespace Restaurant.Devices.Permissions;

/// <summary>
/// bkz. REST-281, REST-322 - şube kutusu ve cihaz yönetimi izinleri.
///
/// <para>
/// İzinler <b>iki tarafa</b> ayrılmıştır (karar, ADR 2026-09-12): kutuyu dükkâna kuran, geceyi
/// orada geçiren ve arızayı çözen taraf <b>host</b>; şubenin yazmaya kapanması ve yazma
/// otoritesinin devri ise kiracının <b>ticari</b> kararıdır. Bu yüzden host yürütür, kiracı
/// <see cref="BranchBoxes.ApproveCutover">onay verir</see>.
/// </para>
///
/// <para>
/// <b>Mevcut izin adları host tarafına ÇEVRİLMEDİ</b>, host için yeni adlar açıldı
/// (<see cref="HostBranchBoxes"/>): kalıcı izin atamalarının anlamı sessizce değişmemeli.
/// Kiracı tarafından kaldırılan uçların (kayıt açma, token üretme, sır döndürme, aktivasyon)
/// tüketicisi hiç olmadı — kiracı UI'si yazılmadı — bu yüzden deprecation penceresi yok.
/// </para>
/// </summary>
public static class DevicesPermissions
{
    public const string GroupName = "Devices";

    /// <summary>
    /// <b>Kiracı tarafı.</b> Kiracı kendi kutusunu görür ve şubesi için geçiş onayı verir;
    /// kutunun kurulumunu ve geçişin yürütülmesini yapmaz.
    /// </summary>
    public static class BranchBoxes
    {
        public const string Default = GroupName + ".BranchBoxes";

        /// <summary>
        /// bkz. REST-322 - şubesi için cutover onayı verme.
        ///
        /// <para>
        /// İzin kiracı genelinde tanımlıdır ama <b>şube kapsamı ayrıca sorulur</b>
        /// (<c>IOrganizationUnitScopeProvider.IsAccessibleAsync</c>): onayı veren, günü kapatan
        /// şube müdürüdür ve başka şubenin kutusuna onay verememelidir. Kapsamı izne gömmek
        /// ABP'nin izin modelinde mümkün değil; bu yüzden kontrol domain'de.
        /// </para>
        /// </summary>
        public const string ApproveCutover = Default + ".ApproveCutover";

        /// <summary>Verilmiş onayı geri alma. Tüketilmiş onay geri alınamaz.</summary>
        public const string RevokeCutoverApproval = Default + ".RevokeCutoverApproval";

        /// <summary>
        /// bkz. REST-321 - hazırlanmış ama tamamlanmamış geçişi iptal etme.
        ///
        /// <para>
        /// Kiracıda da host'ta da (<see cref="HostBranchBoxes.AbortCutover"/>) var ve bu
        /// bilinçli: host teknik arızada, kiracı fikir değişikliğinde iptal eder. Dükkânın
        /// kilitli kalma süresi ancak iki çıkış da varsa kısalır.
        /// </para>
        /// </summary>
        public const string AbortCutover = Default + ".AbortCutover";
    }

    /// <summary>
    /// <b>Host tarafı.</b> Kutu envanteri, provizyon, teşhis, paket üretimi ve geçişin
    /// yürütülmesi. Host kullanıcısının <c>TenantId</c>'si null olduğu için bu uçlar kiracı
    /// filtresini kontrollü biçimde kapatır ve iş yapmadan önce
    /// <c>CurrentTenant.Change(box.TenantId)</c> bloğuna girer.
    /// </summary>
    public static class HostBranchBoxes
    {
        public const string Default = GroupName + ".Host.BranchBoxes";

        public const string Create = Default + ".Create";
        public const string Update = Default + ".Update";

        /// <summary>Provizyon token'ı üretme ve kimlik sırrını döndürme.</summary>
        public const string ManageCredentials = Default + ".ManageCredentials";

        /// <summary>
        /// bkz. REST-322 - başlangıç paketi üretme. <see cref="Activate"/>'ten ayrı çünkü
        /// üretim şube yazmalarını KAPATIR; ikisi aynı ağırlıkta ama aynı eylem değil.
        /// </summary>
        public const string Prepare = Default + ".Prepare";

        /// <summary>Şubenin yazma otoritesini kutuya devretme. Geçerli kiracı onayı şarttır.</summary>
        public const string Activate = Default + ".Activate";

        /// <summary>Aktive EDİLMEMİŞ kutunun kimliğini iptal etme.</summary>
        public const string Revoke = Default + ".Revoke";

        /// <summary>
        /// bkz. REST-321 - AKTİF kutunun acil iptali; onaysız müdahale. Ayrı izin ve zorunlu
        /// gerekçe ister: şubeyi kurtarma bekler hâle getirir ve kutu bir süre daha satabilir.
        /// </summary>
        public const string EmergencyRevoke = Default + ".EmergencyRevoke";

        /// <summary>Kurtarmayı tamamlama; şubenin bulut yazmasını yeniden açar.</summary>
        public const string CompleteRecovery = Default + ".CompleteRecovery";

        /// <summary>bkz. REST-321 - yarıda kalan geçişi host tarafından iptal etme.</summary>
        public const string AbortCutover = Default + ".AbortCutover";
    }

    /// <summary>
    /// bkz. REST-331 - filo yazılım rollout'u (host). Kiracının bu alanda yazma yetkisi yoktur:
    /// sürüm dağıtımı platformun işidir.
    /// </summary>
    public static class HostBranchBoxRollouts
    {
        public const string Default = GroupName + ".Host.BranchBoxRollouts";

        /// <summary>Paket yükleme, sürüm geri çekme, güvenlik zorunluluğu işaretleme.</summary>
        public const string ManageReleases = Default + ".ManageReleases";

        /// <summary>Plan açma, başlatma, halka ilerletme, duraklatma/sürdürme, iptal.</summary>
        public const string ManagePlans = Default + ".ManagePlans";

        /// <summary>Tek kutuya doğrudan hedef atama/temizleme ve kutunun halkasını değiştirme.</summary>
        public const string AssignBoxes = Default + ".AssignBoxes";
    }
}
