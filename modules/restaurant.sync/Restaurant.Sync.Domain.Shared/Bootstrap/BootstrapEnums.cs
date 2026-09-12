namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// bkz. REST-319 - bir entity'nin başlangıç paketindeki yeri.
///
/// <para>
/// Kapsam <b>default-deny</b>'dir: burada sınıflandırılmamış bir entity pakete giremez ve
/// mimari test kırılır. Kalıp <c>SyncReplayRegistry</c>/<c>ReplayBehavior</c>'dan alındı —
/// orada da sınıflandırılmamış bir komut veya event handler host'u açtırmıyor.
/// </para>
/// </summary>
public enum BootstrapSectionKind
{
    /// <summary>
    /// Pakete girmez. Başka kiracı/şube verisi, bulut altyapısı, sırlar ve kutuda yeniden
    /// üretilen kayıtlar buradadır.
    /// </summary>
    Excluded = 0,

    /// <summary>Zorunlu bölüm. Uygulanıp doğrulanmadan kutu <c>Ready</c> olamaz.</summary>
    Required = 1,

    /// <summary>Yerel ekranı zenginleştirir; eksikliği <c>Ready</c>'yi engellemez.</summary>
    Optional = 2,

    /// <summary>
    /// Kendi başına bölüm değil; yalnız başka bir bölümün bağımlılık kapanışı kadar taşınır
    /// (ör. taşınan bir mal kabul belgesinin gösterdiği tedarikçi).
    /// </summary>
    DependencyOnly = 3,

    /// <summary>
    /// bkz. REST-319 karar (b) - kutuya ulaşması ZORUNLU ama pakete GİRMEZ: başka bir senkron
    /// kanalı taşır. Kullanıcı, rol, izin, şube ağacı ve PIN kimlik kanalıyla (REST-297) tam
    /// snapshot olarak gelir; o kanal <c>IdentityUser</c>'ın korumalı ctor'u ve yetki verisinde
    /// damga olmaması gibi tuzakları zaten çözdü ve test edildi. Kutu bu tipi pakette görürse
    /// reddeder; <c>Ready</c> kapısı kanalın tamamlandığını ister.
    /// </summary>
    ExternalChannel = 4
}

/// <summary>
/// bkz. REST-319 - bir bölümün kutunun kiracı/şube kapsamına nasıl daraltıldığı.
///
/// <para>
/// Bu alan yalnız bilgi değil, <b>uyarıdır</b>: <see cref="Manual"/> yazan yerlerde entity'nin
/// global query filtresi kapsamı VERMEZ ve filtre elle yazılmak zorundadır. Bunu bilmeden yazılan
/// bir sorgu başka şubenin verisini pakete koyar — kiracı/şube sınırını delen her bulgu P0'dır.
/// </para>
/// </summary>
public enum BootstrapScopeFilter
{
    /// <summary>
    /// Entity'nin global query filtresi yok veya yetmiyor; filtre bölüm tanımında elle yazılır
    /// ve negatif izolasyon testi zorunludur.
    /// </summary>
    Manual = 0,

    /// <summary>
    /// <c>IMultiTenant</c> + <c>IMultiOrganizationUnit</c>; ABP'nin global filtreleri kapsamı
    /// tek başına verir.
    /// </summary>
    TenantAndOu = 1,

    /// <summary>
    /// Yalnız <c>IMultiTenant</c>. Kiracı geneli tanım verisi; şube ayrımı yoktur ve olmamalıdır
    /// (ör. <c>IngredientDefinition</c>).
    /// </summary>
    TenantOnly = 2
}

/// <summary>
/// bkz. REST-319 - kutunun paket uygulama koşusunun durumu.
///
/// <para>
/// Kutunun <c>BranchBoxStatus</c>'ünden AYRIDIR: o şubenin yazma otoritesinin nerede olduğunu
/// söyler, bu tek bir aktarım denemesinin nerede kaldığını. Bir koşu başarısız olabilir ve kutu
/// yine de <c>Syncing</c> kalır — yeniden denenebilir olması bunu gerektirir.
/// </para>
/// </summary>
public enum BootstrapRunStatus
{
    /// <summary>İndiriliyor veya uygulanıyor.</summary>
    Running = 1,

    /// <summary>Bütün zorunlu bölümler uygulandı ve doğrulandı.</summary>
    Completed = 2,

    /// <summary>Başarısız; son doğrulanmış checkpoint'ten devam edilebilir.</summary>
    Failed = 3
}

/// <summary>bkz. REST-319 - üretilen bir başlangıç paketinin bulut tarafındaki durumu.</summary>
public enum BootstrapPackageStatus
{
    /// <summary>Baseline hazırlanıyor; paket indirilemez.</summary>
    Preparing = 1,

    /// <summary>Bütün zorunlu bölümler üretildi ve özetlendi; indirilebilir.</summary>
    Ready = 2,

    /// <summary>Üretim başarısız; yeniden denenebilir.</summary>
    Failed = 3,

    /// <summary>Son kullanma tarihi geçti veya yerine yenisi üretildi.</summary>
    Expired = 4
}
