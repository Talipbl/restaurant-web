using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Restaurant.Devices.Certificates
{
    /// <summary>
    /// Kutunun SON gönderdiği CSR'ın durumu. Yeni anahtarlı bir CSR eskisinin
    /// yerini alır (kutu başına tek aktif talep).
    /// </summary>
    public enum BranchBoxCertificateRequestStatus
    {
        Pending = 1,

        /// <summary>Bir worker talebi aldı; kira süresi dolarsa yeniden <c>Pending</c> sayılır.</summary>
        Issuing = 2,

        Issued = 3,

        /// <summary>Kalıcı başarısız; kutu yeni bir CSR gönderene kadar yeniden denenmez.</summary>
        Failed = 4
    }

    /// <summary>
    /// Kutunun LAN sertifikasının operasyonel durumu. Sıra önem sırasıdır:
    /// büyük değer daha acildir (liste bu sırayla dizilir).
    /// </summary>
    public enum BranchBoxCertificateHealth
    {
        /// <summary>Kutu yönetilen sertifika döngüsüne hiç katılmadı (kanal kapalı ya da eski sürüm).</summary>
        NotEnrolled = 1,

        Healthy = 2,

        /// <summary>Talep otoritede; kutu mevcut sertifikasıyla sunmaya devam ediyor.</summary>
        Pending = 3,

        /// <summary>Sertifika verildi ama kutu hâlâ başkasını sunuyor (etkinleştirme reddedildi ya da kutu çevrimdışı).</summary>
        NotActivated = 4,

        /// <summary>Kutunun sunduğu sertifika <see cref="BranchBoxCertificateConsts.ExpiryWarningDays"/> içinde bitiyor.</summary>
        ExpiringSoon = 5,

        /// <summary>Son talep kalıcı başarısız; müdahale ister.</summary>
        Failed = 6,

        /// <summary>Kutunun sunduğu sertifikanın süresi dolmuş: terminaller bağlanamaz.</summary>
        Expired = 7
    }

    public static class BranchBoxCertificateConsts
    {
        /// <summary>
        /// Uyarı eşiği (gün). Kutu 30 gün kala yenilemeye başlar; 14 gün kalmışsa yenileme birkaç
        /// kez üst üste başarısız olmuştur (kutudaki <c>CertificateExpiryWarningDays</c> ile aynı).
        /// </summary>
        public const int ExpiryWarningDays = 14;

        /// <summary>Verilen sertifikanın kutuda etkinleşmesi için tanınan süre; sonrası <c>NotActivated</c>.</summary>
        public static readonly TimeSpan ActivationGrace = TimeSpan.FromHours(24);

        public const int ProtocolVersion = 1;

        public const int MaxCsrLength = 8 * 1024;

        public const int MaxCertificateChainLength = 16 * 1024;

        public const int MaxHostNameLength = 253;

        public const int MaxLanAddressLength = 45;

        /// <summary>Heartbeat'te bildirilen yerel ağ adresi sayısı ve saklanan listenin uzunluğu.</summary>
        public const int MaxReportedLanAddressCount = 8;

        public const int MaxReportedLanAddressesLength = 256;

        public const int MaxErrorCodeLength = 128;

        public const int MaxThumbprintLength = 64;

        /// <summary>Bitişe bu kadar gün kala kutu yeni CSR üretir (Let's Encrypt'in önerdiği pencere).</summary>
        public const int RenewBeforeDays = 30;

        /// <summary>Geçici hatada azami deneme; sonra talep kalıcı başarısız sayılır.</summary>
        public const int MaxIssueAttempts = 5;
    }

    /// <summary>
    /// Sertifika akışının hata KODLARI (kutu ve bulut aynı kodları kullanır).
    /// </summary>
    public static class BranchBoxCertificateErrorCodes
    {
        public const string IssuerNotConfigured = "Certificate:IssuerNotConfigured";
        public const string IssuanceFailed = "Certificate:IssuanceFailed";
        public const string ChainInvalid = "Certificate:ChainInvalid";
        public const string KeyMismatch = "Certificate:KeyMismatch";
        public const string HostNameMismatch = "Certificate:HostNameMismatch";
        public const string ActivationFailed = "Certificate:ActivationFailed";
        public const string HandshakeFailed = "Certificate:HandshakeFailed";
        public const string ExpiringSoon = "Certificate:ExpiringSoon";
        public const string Expired = "Certificate:Expired";
        public const string LanAddressUnavailable = "Certificate:LanAddressUnavailable";

        /* Bulutun CSR'ı REDDETME sebepleri; kutu yeni bir anahtarla yeniden dener. */

        /// <summary>CSR çözülemedi ya da imzası geçersiz.</summary>
        public const string CsrInvalid = "Certificate:CsrInvalid";

        /// <summary>CSR'daki adlar kutuya atanmış ad değil (tam olarak tek DNS adı beklenir).</summary>
        public const string CsrHostNameMismatch = "Certificate:CsrHostNameMismatch";

        /// <summary>Anahtar algoritması izinli değil (yalnız ECDSA P-256).</summary>
        public const string CsrKeyNotAllowed = "Certificate:CsrKeyNotAllowed";

        /// <summary>Bildirilen LAN adresi özel (RFC 1918) bir IPv4 adresi değil.</summary>
        public const string LanAddressNotPrivate = "Certificate:LanAddressNotPrivate";
    }

    /// <summary>
    /// Kutunun LAN adı. <b>Opak</b>: kutu kimliğinin özetinden türetilir.
    ///
    /// <para>
    /// Sertifikadaki her ad Certificate Transparency günlüklerinde herkese açık yayımlanır;
    /// kiracı ya da şube adı taşıyan bir etiket müşteri listesini ve şube adlarını kamuya açardı,
    /// yeniden adlandırmada da sertifika değişmek zorunda kalırdı (bilinçli karar).
    /// Ad kutunun ömrü boyunca sabittir; terminaller onu kurulumda bir kez alır.
    /// </para>
    /// </summary>
    public static class BranchBoxHostNames
    {
        public const string LabelPrefix = "b-";

        public static string For(Guid boxId, string zone)
        {
            if (string.IsNullOrWhiteSpace(zone))
            {
                throw new ArgumentException("Sertifika bölgesi boş olamaz.", nameof(zone));
            }

            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(boxId.ToString("D", CultureInfo.InvariantCulture)));
            return LabelPrefix + Convert.ToHexString(hash, 0, 6).ToLowerInvariant() + "." +
                   zone.Trim().TrimEnd('.').ToLowerInvariant();
        }
    }
}
