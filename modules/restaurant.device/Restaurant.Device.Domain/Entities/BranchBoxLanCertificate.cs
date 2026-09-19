using Restaurant.Devices.Certificates;
using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Devices.Entities
{
    /// <summary>
    /// bkz. REST-331 Faz 4 - kutunun şube LAN'ında sunduğu TLS sertifikasının bulut tarafı; kutu
    /// başına tek satır.
    ///
    /// <para>
    /// <b>Özel anahtar buluta hiç gelmez:</b> kutu anahtarı kendisi üretir ve yalnız CSR gönderir.
    /// Bulut ACME (DNS-01) ile sertifikayı alır ve buraya yazar; kutu bir sonraki çağrısında alıp
    /// kendi anahtarıyla eşleştirerek etkinleştirir. Satır bu yüzden bir <b>talep kuyruğu</b> ile
    /// <b>posta kutusu</b>dur, sertifikanın otoritesi değildir — kutuda neyin çalıştığı kutunun
    /// bildirdiği <see cref="ReportedThumbprint"/>'tan okunur.
    /// </para>
    ///
    /// <para>
    /// Satır kutu başına tek olduğu için "tek aktif talep" yapısaldır: farklı anahtarlı yeni bir
    /// CSR öncekinin yerine geçer. Verilmiş son sertifika (<see cref="CertificateChainPem"/>) yeni
    /// talep sonuçlanana kadar yerinde kalır; kutu onu zaten kullanıyordur.
    /// </para>
    /// </summary>
    public class BranchBoxLanCertificate : AggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public Guid BranchBoxId { get; private set; }

        /// <summary>Kutunun opak LAN adı (bkz. <see cref="BranchBoxHostNames"/>).</summary>
        public string HostName { get; private set; } = null!;

        /* ----------------------------------------
         * LAN adresi → A kaydı
         * ---------------------------------------- */

        /// <summary>Kutunun bildirdiği özel IPv4 adresi.</summary>
        public string? LanAddress { get; private set; }

        /// <summary>DNS'e en son başarıyla yazılan adres; <see cref="LanAddress"/>'ten farklıysa kayıt güncellenir.</summary>
        public string? PublishedLanAddress { get; private set; }

        public DateTime? LanAddressPublishedAt { get; private set; }

        /* ----------------------------------------
         * Son CSR
         * ---------------------------------------- */

        public BranchBoxCertificateRequestStatus? RequestStatus { get; private set; }

        public string? CsrPem { get; private set; }

        /// <summary>CSR'daki genel anahtarın SubjectPublicKeyInfo SHA-256'sı (hex).</summary>
        public string? CsrPublicKeySha256 { get; private set; }

        public DateTime? RequestedAt { get; private set; }

        public int Attempts { get; private set; }

        /// <summary>
        /// Worker'ın satıra yeniden bakacağı an: bir sonraki deneme, <c>Issuing</c> kirasının bitişi
        /// ya da erteleme. A kaydı işi de bu kapıya tabidir.
        /// </summary>
        public DateTime? NextAttemptAt { get; private set; }

        public string? ErrorCode { get; private set; }

        /* ----------------------------------------
         * Verilmiş son sertifika
         * ---------------------------------------- */

        /// <summary>Yaprak + ara sertifikalar (PEM). Özel anahtar YOK.</summary>
        public string? CertificateChainPem { get; private set; }

        public string? CertificatePublicKeySha256 { get; private set; }

        public string? Thumbprint { get; private set; }

        public DateTime? NotBefore { get; private set; }

        public DateTime? NotAfter { get; private set; }

        public DateTime? IssuedAt { get; private set; }

        /* ----------------------------------------
         * Kutunun bildirdiği (kutuda fiilen çalışan) sertifika
         * ---------------------------------------- */

        public string? ReportedThumbprint { get; private set; }

        public DateTime? ReportedNotAfter { get; private set; }

        public DateTime? ReportedAt { get; private set; }

        protected BranchBoxLanCertificate()
        {
        }

        public BranchBoxLanCertificate(Guid id, BranchBox box, string hostName) : base(id)
        {
            TenantId = box.TenantId;
            OrganizationUnitId = box.OrganizationUnitId;
            BranchBoxId = box.Id;
            HostName = Check.NotNullOrWhiteSpace(hostName, nameof(hostName), BranchBoxCertificateConsts.MaxHostNameLength);
        }

        /// <summary>A kaydı bildirilen adresin gerisinde mi.</summary>
        public bool NeedsDnsPublish => LanAddress != null && LanAddress != PublishedLanAddress;

        /// <summary>Talep worker tarafından işlenmeye hazır mı (bekleyen ya da kirası dolmuş).</summary>
        public bool IsIssueDue(DateTime now) =>
            RequestStatus is BranchBoxCertificateRequestStatus.Pending or BranchBoxCertificateRequestStatus.Issuing &&
            (NextAttemptAt == null || NextAttemptAt <= now);

        /// <summary>
        /// bkz. REST-331 Faz 5/6 - operasyonel durum. Süre KUTUNUN SUNDUĞU sertifikadan okunur
        /// (<see cref="ReportedNotAfter"/>), bulutun verdiğinden değil: terminallerin gördüğü odur.
        /// Verilmiş ama etkinleşmemiş yeni sertifika eskinin bitişini ertelemez.
        /// </summary>
        public BranchBoxCertificateHealth EvaluateHealth(DateTime now)
        {
            if (ReportedNotAfter is { } notAfter && notAfter <= now)
            {
                return BranchBoxCertificateHealth.Expired;
            }

            if (RequestStatus == BranchBoxCertificateRequestStatus.Failed)
            {
                return BranchBoxCertificateHealth.Failed;
            }

            if (ReportedNotAfter is { } served &&
                served - now <= TimeSpan.FromDays(BranchBoxCertificateConsts.ExpiryWarningDays))
            {
                return BranchBoxCertificateHealth.ExpiringSoon;
            }

            if (Thumbprint != null && ReportedThumbprint != Thumbprint &&
                IssuedAt is { } issued && now - issued > BranchBoxCertificateConsts.ActivationGrace)
            {
                return BranchBoxCertificateHealth.NotActivated;
            }

            if (RequestStatus is BranchBoxCertificateRequestStatus.Pending or BranchBoxCertificateRequestStatus.Issuing ||
                (Thumbprint != null && ReportedThumbprint != Thumbprint))
            {
                return BranchBoxCertificateHealth.Pending;
            }

            return Thumbprint != null ? BranchBoxCertificateHealth.Healthy : BranchBoxCertificateHealth.NotEnrolled;
        }

        /// <summary>Son CSR için verilmiş sertifika hazır mı.</summary>
        public bool HasIssuedCertificateForCurrentRequest =>
            RequestStatus == BranchBoxCertificateRequestStatus.Issued && CertificateChainPem != null;

        /// <summary>
        /// Bölge yapılandırması değişirse ad da değişir. Eski A kaydı yeni adı kapsamaz; yayın
        /// sıfırlanır. Eski sertifikanın adı artık tutmadığı için kutu yeni CSR üretir.
        /// </summary>
        public void SetHostName(string hostName)
        {
            hostName = Check.NotNullOrWhiteSpace(hostName, nameof(hostName), BranchBoxCertificateConsts.MaxHostNameLength);
            if (hostName == HostName)
            {
                return;
            }

            HostName = hostName;
            PublishedLanAddress = null;
            LanAddressPublishedAt = null;
        }

        public void RecordLanAddress(string? lanAddress)
        {
            if (lanAddress == null || lanAddress == LanAddress)
            {
                return;
            }

            LanAddress = Check.Length(lanAddress, nameof(lanAddress), BranchBoxCertificateConsts.MaxLanAddressLength);

            // Adres değişti: terminaller eski adrese gidiyor, A kaydı bekletilmemeli. Kiralanmış
            // talebin kirası korunur (sonucu yazacak örnek onu bekliyor).
            if (RequestStatus != BranchBoxCertificateRequestStatus.Issuing)
            {
                NextAttemptAt = null;
            }
        }

        public void MarkLanAddressPublished(string address, DateTime now)
        {
            PublishedLanAddress = address;
            LanAddressPublishedAt = now;
        }

        /// <summary>
        /// Yeni CSR'ı kabul eder. Aynı anahtarın tekrarı (kutu yanıtı alamayıp yeniden gönderdi)
        /// talebi sıfırlamaz — yoksa her tekrar ACME'de yeni bir sipariş, yani hız sınırı yerdi.
        /// Kalıcı başarısız bir talep ise ancak YENİ anahtarla yeniden açılır.
        /// </summary>
        /// <returns>Yeni talep açıldıysa true.</returns>
        public bool Submit(string csrPem, string publicKeySha256, DateTime now)
        {
            Check.NotNullOrWhiteSpace(csrPem, nameof(csrPem), BranchBoxCertificateConsts.MaxCsrLength);
            Check.NotNullOrWhiteSpace(publicKeySha256, nameof(publicKeySha256));

            if (publicKeySha256 == CsrPublicKeySha256)
            {
                return false;
            }

            CsrPem = csrPem;
            CsrPublicKeySha256 = publicKeySha256;
            RequestStatus = BranchBoxCertificateRequestStatus.Pending;
            RequestedAt = now;
            Attempts = 0;
            NextAttemptAt = now;
            ErrorCode = null;
            return true;
        }

        /// <summary>Worker talebi alır; kira süresince başka bir örnek aynı talebi işlemez.</summary>
        public void BeginIssue(DateTime now, TimeSpan lease)
        {
            if (!IsIssueDue(now))
            {
                throw new BusinessException(DevicesErrorCodes.CertificateRequestNotDue);
            }

            RequestStatus = BranchBoxCertificateRequestStatus.Issuing;
            Attempts++;
            NextAttemptAt = now + lease;
        }

        /// <summary>
        /// Verilen sertifikayı yazar. Anahtarı CSR'la tutmayan bir sertifika kutuda hiçbir zaman
        /// etkinleşemez; yazılmaz, hata olarak döner.
        /// </summary>
        public void CompleteIssue(
            string chainPem,
            string publicKeySha256,
            string thumbprint,
            DateTime notBefore,
            DateTime notAfter,
            DateTime now)
        {
            Check.NotNullOrWhiteSpace(chainPem, nameof(chainPem), BranchBoxCertificateConsts.MaxCertificateChainLength);

            if (publicKeySha256 != CsrPublicKeySha256)
            {
                throw new BusinessException(DevicesErrorCodes.CertificateKeyMismatch);
            }

            CertificateChainPem = chainPem;
            CertificatePublicKeySha256 = publicKeySha256;
            Thumbprint = Check.Length(thumbprint, nameof(thumbprint), BranchBoxCertificateConsts.MaxThumbprintLength);
            NotBefore = notBefore;
            NotAfter = notAfter;
            IssuedAt = now;
            RequestStatus = BranchBoxCertificateRequestStatus.Issued;
            NextAttemptAt = null;
            ErrorCode = null;
        }

        /// <summary>
        /// Denemeyi başarısız kaydeder. Geçici hatada üstel geri çekilmeyle yeniden denenir;
        /// deneme sınırı dolunca ya da hata kalıcıysa talep <c>Failed</c> olur.
        /// </summary>
        public void FailIssue(string errorCode, bool permanent, DateTime now)
        {
            ErrorCode = errorCode.Length <= BranchBoxCertificateConsts.MaxErrorCodeLength
                ? errorCode
                : errorCode[..BranchBoxCertificateConsts.MaxErrorCodeLength];

            if (permanent || Attempts >= BranchBoxCertificateConsts.MaxIssueAttempts)
            {
                RequestStatus = BranchBoxCertificateRequestStatus.Failed;
                NextAttemptAt = null;
                return;
            }

            RequestStatus = BranchBoxCertificateRequestStatus.Pending;
            NextAttemptAt = now + TimeSpan.FromMinutes(5 * Math.Pow(3, Math.Max(0, Attempts - 1)));
        }

        /// <summary>
        /// Satırı bir süre worker'ın gözünden çıkarır (kiracı bayrağı kapalı, kutu bağlanamaz).
        /// Aksi hâlde işlenemeyen satırlar her turda sıranın başını tutar, diğer kutular aç kalırdı.
        /// </summary>
        public void Defer(DateTime until)
        {
            NextAttemptAt = until;
        }

        public void RecordBoxReport(string? thumbprint, DateTime? notAfter, DateTime now)
        {
            ReportedThumbprint = string.IsNullOrWhiteSpace(thumbprint)
                ? null
                : Check.Length(thumbprint, nameof(thumbprint), BranchBoxCertificateConsts.MaxThumbprintLength);
            ReportedNotAfter = notAfter;
            ReportedAt = now;
        }
    }
}
