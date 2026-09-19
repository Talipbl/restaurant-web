using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Restaurant.Devices.Certificates
{
    /// <summary>
    /// bkz. REST-331 Faz 4 - kutunun SON gönderdiği CSR'ın durumu. Yeni anahtarlı bir CSR eskisinin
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

    public static class BranchBoxCertificateConsts
    {
        public const int ProtocolVersion = 1;

        public const int MaxCsrLength = 8 * 1024;

        public const int MaxCertificateChainLength = 16 * 1024;

        public const int MaxHostNameLength = 253;

        public const int MaxLanAddressLength = 45;

        public const int MaxErrorCodeLength = 128;

        public const int MaxThumbprintLength = 64;

        /// <summary>Bitişe bu kadar gün kala kutu yeni CSR üretir (Let's Encrypt'in önerdiği pencere).</summary>
        public const int RenewBeforeDays = 30;

        /// <summary>Geçici hatada azami deneme; sonra talep kalıcı başarısız sayılır.</summary>
        public const int MaxIssueAttempts = 5;
    }

    /// <summary>
    /// bkz. REST-331 Faz 4 - sertifika akışının hata KODLARI (kutu ve bulut aynı kodları kullanır).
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
    /// bkz. REST-331 Faz 4 - kutunun LAN adı. <b>Opak</b>: kutu kimliğinin özetinden türetilir.
    ///
    /// <para>
    /// Sertifikadaki her ad Certificate Transparency günlüklerinde herkese açık yayımlanır;
    /// kiracı ya da şube adı taşıyan bir etiket müşteri listesini ve şube adlarını kamuya açardı,
    /// yeniden adlandırmada da sertifika değişmek zorunda kalırdı (kullanıcı kararı, 18 Eylül 2026).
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
