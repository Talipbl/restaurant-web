using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Volo.Abp.Auditing;

namespace Restaurant.Sync.Dtos
{
    /// <summary>
    /// bkz. REST-297 - kutunun kimlik anlık görüntüsü isteği. Katalogla AYNI kimlik sözleşmesi:
    /// kutu sırrıyla doğrulanır, kullanıcı oturumu yoktur.
    ///
    /// Kiracı ve şube istekte TAŞINMAZ; kutunun bulut kaydından okunur. İstemcinin söylediğine
    /// güvenmek, çalınmış bir kutu sırrıyla başka şubenin KULLANICI listesini indirmeye kapı
    /// açardı — kataloğa göre çok daha ağır bir sızıntı.
    /// </summary>
    public class IdentitySyncRequestDto : ISyncChangeFeedRequest
    {
        [Required]
        public Guid BoxId { get; set; }

        /// <summary>Kutunun kimlik sırrı; bulutta yalnızca hash'i durur.</summary>
        [Required]
        [DisableAuditing]
        public string Credential { get; set; } = string.Empty;

        /// <summary>
        /// Kutunun elindeki kullanıcı sürümü. <c>null</c> ise tam liste döner. Yalnızca
        /// KULLANICILAR için geçerlidir; roller ve izinler her turda bütün olarak gelir
        /// (bkz. <see cref="IdentitySnapshotDto.Roles"/>).
        /// </summary>
        public DateTime? Since { get; set; }

        public Guid? FeedGeneration { get; set; }

        public long? AfterSequence { get; set; }
    }

    /// <summary>
    /// bkz. REST-297 - kutuda yerel giriş için gereken kimlik verisi.
    ///
    /// <para>
    /// <b>Parola hash'i TAŞINMAZ.</b> ADR gereği kutuda giriş PIN iledir; parola ile tam giriş
    /// yalnızca çevrimiçidir. Çalınan bir kutu parola doğrulama materyali taşımamalıdır.
    /// </para>
    ///
    /// <para>
    /// <b>Kullanıcılar delta, roller ve izinler tam gelir.</b> Bu asimetri ABP'nin veri
    /// modelinden geliyor, tercihten değil: <c>IdentityUser</c> tam denetimli ve soft delete'tir,
    /// yani "ne zaman değişti" ve "silindi mi" sorularına cevap verir. Buna karşılık
    /// <c>IdentityRole</c>'da <c>LastModificationTime</c> YOKTUR ve silme fizikseldir;
    /// <c>PermissionGrant</c>'te ise hiçbir denetim alanı yoktur. Bu ikisi için damgaya dayalı
    /// delta sessizce yanlış sonuç verirdi: rolden alınan bir izin kutuda sonsuza dek yaşardı.
    /// İkisi de küçük olduğu için her turda bütün gönderilir ve kutu yereli AYNALAR.
    /// </para>
    /// </summary>
    public class IdentitySnapshotDto : ISyncChangeFeedResponse
    {
        /// <summary>Kutu tanındı mı. False ise diğer alanlar anlamsızdır ve listeler boştur.</summary>
        public bool Accepted { get; set; }

        /// <summary>Kutu iptal edilmiş. "Buluta ulaşamıyorum" ile KARIŞTIRILMAMALIDIR.</summary>
        public bool IsRevoked { get; set; }

        public DateTime ServerTime { get; set; }

        /// <summary>
        /// Kutunun bir sonraki istekte <c>Since</c> olarak göndereceği damga; SUNUCU saatinden
        /// türer. Yalnızca snapshot atomik olarak uygulandıktan sonra kaydedilmelidir.
        /// </summary>
        public DateTime Version { get; set; }

        /// <summary>Bu yanıt tam kullanıcı listesi mi, delta mı.</summary>
        public bool IsFullSnapshot { get; set; }

        /// <summary>
        /// Kullanıcı sayfası sınırına takıldı mı. True ise kutu sürümü kaydedip hemen tekrar
        /// çağırır.
        /// </summary>
        public bool HasMore { get; set; }

        public bool UsesChangeFeed { get; set; }
        public Guid? FeedGeneration { get; set; }
        public long? FromSequence { get; set; }
        public long? ToSequence { get; set; }
        public long? MinAvailableSequence { get; set; }
        public bool ResetRequired { get; set; }
        public List<SyncChangeFeedEnvelopeDto> Changes { get; set; } = new();

        public List<IdentityUserSnapshotDto> Users { get; set; } = new();

        /// <summary>Her turda BÜTÜN gelir; kutu listede olmayan rolü siler.</summary>
        public List<IdentityRoleSnapshotDto> Roles { get; set; } = new();

        /// <summary>
        /// Kutunun şubesi ve ATALARI. Kullanıcı-şube ataması bu satırlara yabancı anahtarla
        /// bağlı olduğu için taşınmak zorunda: satırlar olmadan ilk senkron FK ihlaliyle düşer.
        /// Ayrıca kutudaki şube bağlamı uçları (erişilebilir şube listesi) bu satırları okur.
        /// </summary>
        public List<OrganizationUnitSnapshotDto> OrganizationUnits { get; set; } = new();

        /// <summary>Her turda BÜTÜN gelir; kutu listede olmayan izin kaydını siler.</summary>
        public List<PermissionGrantSnapshotDto> PermissionGrants { get; set; } = new();

        /// <summary>
        /// Bu şubede giriş yapabilecek TÜM kullanıcıların kimlikleri; her turda bütün gelir.
        ///
        /// Delta bu soruya cevap veremez: kullanıcı şubeden çıkarıldığında kaydı silinmez,
        /// yalnızca kapsam sorgusuyla EŞLEŞMEZ olur — yani delta'da hiç görünmez ve kutu onu
        /// sonsuza dek giriş yapabilir sayardı. Kutu bu listede olmayan yerel kullanıcıyı
        /// pasifleştirir.
        /// </summary>
        public List<Guid> AuthorizedUserIds { get; set; } = new();

        /// <summary>
        /// Yetki kümesi (şubeler, roller, izinler, yetkili kullanıcı listesi) bu yanıtta taşınıyor
        /// mu. Kabul edilen her yanıtta doludur.
        ///
        /// <para>
        /// Bir ara tasarımda bu küme yalnız SON sayfada gönderiliyordu; amaç sayfalı ilk senkronda
        /// aynı listeyi tekrar tekrar yollamamaktı. Yanlıştı ve testte FK ihlali olarak patladı:
        /// kullanıcı-rol ve kullanıcı-şube atamaları o satırlara yabancı anahtarla bağlı, yani
        /// roller kullanıcılardan ÖNCE inmek zorunda. Kümenin kendisi zaten sayfaya değil tüm
        /// kapsama göre hesaplandığı için her sayfada göndermek de doğru sonucu verir; veri
        /// küçüktür (şube + rol + izin), kullanıcı listesi değildir.
        /// </para>
        /// </summary>
        public bool ContainsAuthorizationSet { get; set; }
    }

    /// <summary>
    /// Kutuda giriş yapabilecek kullanıcı. PIN alanları burada, ayrı bir listede değil: PIN
    /// kullanıcıyla bire birdir ve ikisinin ayrı uygulanması, kullanıcının inip PIN'inin inmediği
    /// bir ara durum üretirdi — o durumda kasiyer giriş ekranını görür ama giremez.
    /// </summary>
    public class IdentityUserSnapshotDto
    {
        public Guid Id { get; set; }

        /// <summary>Merkezde silinmiş. Kutu satırı kaldırmaz, işaretler; denetim izi kaybolmasın.</summary>
        public bool IsDeleted { get; set; }

        public string UserName { get; set; } = string.Empty;

        public string NormalizedUserName { get; set; } = string.Empty;

        public string? Name { get; set; }

        public string? Surname { get; set; }

        public string? Email { get; set; }

        public string? NormalizedEmail { get; set; }

        public bool EmailConfirmed { get; set; }

        public string? PhoneNumber { get; set; }

        public bool IsActive { get; set; }

        public bool LockoutEnabled { get; set; }

        public DateTimeOffset? LockoutEnd { get; set; }

        public int AccessFailedCount { get; set; }

        public bool ShouldChangePasswordOnNextLogin { get; set; }

        /// <summary>
        /// Oturum geçerliliğinin dayanağı. Parola materyali DEĞİLDİR, rastgele bir damgadır;
        /// merkezde parola değiştiğinde döner ve kutu bunu görünce açık oturumu düşürebilir.
        /// Taşınmasaydı "parola değişti, oturum kapansın" kuralının kutuda karşılığı olmazdı.
        /// </summary>
        public string? SecurityStamp { get; set; }

        public List<Guid> RoleIds { get; set; } = new();

        public List<Guid> OrganizationUnitIds { get; set; } = new();

        /// <summary>
        /// <c>UserPin.PinHash</c>. Kullanıcının PIN'i yoksa <c>null</c>'dır ve kutu o kullanıcıyı
        /// PIN kurulumuna yönlendirir. Hash <c>IPasswordHasher</c> biçimindedir ve tuzu kendi
        /// içinde taşır, bu yüzden kutuda yeniden hash'lemeye gerek yoktur.
        /// </summary>
        [DisableAuditing]
        public string? PinHash { get; set; }

        public DateTime? PinSetAt { get; set; }
    }

    /// <summary>
    /// Şube. Hiyerarşi <c>Code</c> ile taşınır ("00001.00002", "00001"in altıdır); kutu bu kodu
    /// olduğu gibi kopyalar, kendi kodunu üretmez — üretseydi bulut ile kutudaki hiyerarşi
    /// ayrışır ve erişim hesabı iki tarafta farklı sonuç verirdi.
    /// </summary>
    public class OrganizationUnitSnapshotDto
    {
        public Guid Id { get; set; }

        public Guid? ParentId { get; set; }

        public string Code { get; set; } = string.Empty;

        public string DisplayName { get; set; } = string.Empty;
    }

    /// <summary>Rol. Denetim damgası olmadığı için her turda bütün gelir.</summary>
    public class IdentityRoleSnapshotDto
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string NormalizedName { get; set; } = string.Empty;

        public bool IsDefault { get; set; }

        public bool IsStatic { get; set; }

        public bool IsPublic { get; set; }
    }

    /// <summary>
    /// İzin kaydı. ABP'de <c>(ProviderName, ProviderKey, Name)</c> üçlüsü doğal anahtardır;
    /// <c>Id</c> taşınmaz çünkü kutuda yeniden üretilir ve iki tarafta aynı olması gerekmez.
    /// </summary>
    public class PermissionGrantSnapshotDto
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>ABP sağlayıcı adı: <c>R</c> rol, <c>U</c> kullanıcı.</summary>
        public string ProviderName { get; set; } = string.Empty;

        public string ProviderKey { get; set; } = string.Empty;
    }
}
