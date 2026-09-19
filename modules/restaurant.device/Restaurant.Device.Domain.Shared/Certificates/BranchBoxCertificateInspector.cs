using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Restaurant.Devices.Certificates
{
    /// <summary>CSR incelemesinin sonucu. <see cref="ErrorCode"/> doluysa CSR reddedilir.</summary>
    public sealed record BranchBoxCsrInspection(string? ErrorCode, string? PublicKeySha256)
    {
        public bool IsValid => ErrorCode == null;
    }

    /// <summary>
    /// bkz. REST-331 Faz 4 - CSR ve sertifika incelemesi. Bulut ve kutu AYNI kodu kullanır:
    /// "bu sertifika bu anahtarın mı" sorusunun iki tarafta farklı cevaplanması, bulutun doğru
    /// saydığı sertifikanın kutuda hiç etkinleşmemesi demektir.
    /// </summary>
    public static class BranchBoxCertificateInspector
    {
        /// <summary>id-ecPublicKey.</summary>
        private const string EcPublicKeyOid = "1.2.840.10045.2.1";

        /// <summary>Anahtar parametresi olarak DER kodlu secp256r1 (P-256) OID'i.</summary>
        private static readonly byte[] P256Parameters =
            { 0x06, 0x08, 0x2A, 0x86, 0x48, 0xCE, 0x3D, 0x03, 0x01, 0x07 };

        private const string SubjectAltNameOid = "2.5.29.17";

        /// <summary>SubjectPublicKeyInfo'nun SHA-256'sı (küçük harf hex); anahtar eşleştirmenin tek ölçüsü.</summary>
        public static string PublicKeySha256(PublicKey publicKey) =>
            Convert.ToHexString(SHA256.HashData(publicKey.ExportSubjectPublicKeyInfo())).ToLowerInvariant();

        public static string PublicKeySha256(X509Certificate2 certificate) => PublicKeySha256(certificate.PublicKey);

        /// <summary>
        /// CSR'ı doğrular: imza geçerli, anahtar ECDSA P-256, adlar tam olarak kutuya atanmış TEK
        /// DNS adı (IP adresi yok). ACME otoritesi de adları denetler; buradaki denetim, başka bir
        /// kutunun adına sertifika istemeyi ve hız sınırını boşa yemeyi baştan keser.
        /// </summary>
        public static BranchBoxCsrInspection InspectCsr(string csrPem, string expectedHostName)
        {
            CertificateRequest request;
            try
            {
                // İmza her durumda DOĞRULANIR (SkipSignatureValidation verilmedikçe); kendi anahtarıyla
                // imzalanmamış CSR düşer. Uzantılar ise varsayılan seçenekte HİÇ yüklenmez — SAN listesi
                // sessizce boş gelir ve her CSR "ad tutmuyor" sayılır. Uzantıları yalnız OKUYORUZ,
                // sertifikaya kopyalamıyoruz; "Unsafe" adı kopyalama senaryosu içindir.
                request = CertificateRequest.LoadSigningRequestPem(
                    csrPem, HashAlgorithmName.SHA256, CertificateRequestLoadOptions.UnsafeLoadCertificateExtensions);
            }
            catch (Exception ex) when (ex is CryptographicException or ArgumentException)
            {
                return new BranchBoxCsrInspection(BranchBoxCertificateErrorCodes.CsrInvalid, null);
            }

            if (request.PublicKey.Oid.Value != EcPublicKeyOid ||
                !request.PublicKey.EncodedParameters.RawData.AsSpan().SequenceEqual(P256Parameters))
            {
                return new BranchBoxCsrInspection(BranchBoxCertificateErrorCodes.CsrKeyNotAllowed, null);
            }

            if (!HasOnlyName(request, expectedHostName))
            {
                return new BranchBoxCsrInspection(BranchBoxCertificateErrorCodes.CsrHostNameMismatch, null);
            }

            return new BranchBoxCsrInspection(null, PublicKeySha256(request.PublicKey));
        }

        /// <summary>
        /// LAN adresi özel bir IPv4 adresi mi (10/8, 172.16/12, 192.168/16). Kamuya açık bir adresi
        /// A kaydına yazmak kutunun adını başka birinin sunucusuna yönlendirmek olurdu; loopback
        /// ve link-local ise terminallerden erişilemez.
        /// </summary>
        public static bool IsPrivateLanAddress(string? address)
        {
            if (string.IsNullOrWhiteSpace(address) ||
                !IPAddress.TryParse(address, out var ip) ||
                ip.AddressFamily != AddressFamily.InterNetwork ||
                ip.ToString() != address)
            {
                return false;
            }

            var b = ip.GetAddressBytes();
            return b[0] == 10 ||
                   (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
                   (b[0] == 192 && b[1] == 168);
        }

        /// <summary>
        /// ACME'nin döndürdüğü PEM zincirini çözer; ilk sertifika yapraktır (RFC 8555 §7.4.2).
        /// Dönen yaprak ve ara sertifikaları çağıran elden çıkarır.
        /// </summary>
        public static (X509Certificate2 Leaf, X509Certificate2Collection Intermediates) ParseChain(string chainPem)
        {
            var all = new X509Certificate2Collection();
            all.ImportFromPem(chainPem);
            if (all.Count == 0)
            {
                throw new CryptographicException("Zincirde sertifika yok.");
            }

            var intermediates = new X509Certificate2Collection();
            for (var i = 1; i < all.Count; i++)
            {
                intermediates.Add(all[i]);
            }

            return (all[0], intermediates);
        }

        private static bool HasOnlyName(CertificateRequest request, string expectedHostName)
        {
            // Konu boş olabilir; doluysa yalnız CN=<ad> kabul edilir.
            var subject = request.SubjectName.Name;
            if (!string.IsNullOrEmpty(subject) &&
                !string.Equals(subject, "CN=" + expectedHostName, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var sanExtensions = request.CertificateExtensions.Where(x => x.Oid?.Value == SubjectAltNameOid).ToList();
            if (sanExtensions.Count != 1)
            {
                return false;
            }

            var san = new X509SubjectAlternativeNameExtension(sanExtensions[0].RawData, sanExtensions[0].Critical);
            var dnsNames = san.EnumerateDnsNames().ToList();

            return dnsNames.Count == 1 &&
                   string.Equals(dnsNames[0], expectedHostName, StringComparison.OrdinalIgnoreCase) &&
                   !san.EnumerateIPAddresses().Any();
        }
    }
}
