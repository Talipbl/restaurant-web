using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Settings;
using Volo.Abp.Uow;

namespace Restaurant.Devices.Certificates
{
    /// <summary>Kutunun sertifika çağrısının sonucu.</summary>
    public sealed record BranchBoxCertificateExchange(
        string HostName,
        BranchBoxLanCertificate Certificate,
        string? RejectionCode);

    /// <summary>
    /// bkz. REST-331 Faz 4 - kutu LAN sertifikasının bulut tarafı kuralları.
    ///
    /// <para>
    /// <b>Verme iş biriminin DIŞINDA yapılır.</b> ACME DNS-01 siparişi dakikalar sürer (TXT kaydının
    /// yayılması, otoritenin doğrulaması); o süre boyunca bir veritabanı işlemi açık tutulamaz. Akış
    /// üç adımdır: talebi kirala (kaydet) → otoriteye git (işlemsiz) → sonucu yaz (kaydet). Kira,
    /// birden çok bulut örneğinin aynı talebi işlemesini <c>ConcurrencyStamp</c> ile engeller;
    /// örnek çökerse kira dolar ve talep yeniden alınır.
    /// </para>
    /// </summary>
    public class BranchBoxCertificateManager : DomainService
    {
        /// <summary>İşlenemeyen satırın (bayrak kapalı, kutu bağlanamaz) yeniden bakılma aralığı.</summary>
        public static readonly TimeSpan SkippedRowDeferral = TimeSpan.FromHours(1);

        public static readonly TimeSpan DnsRetryDelay = TimeSpan.FromMinutes(5);

        private readonly IRepository<BranchBoxLanCertificate, Guid> _certificateRepository;
        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly BranchBoxChannelHealthManager _channelHealthManager;
        private readonly IBranchBoxCertificateIssuer _issuer;
        private readonly IBranchBoxLanDnsPublisher _dnsPublisher;
        private readonly IUnitOfWorkManager _unitOfWorkManager;
        private readonly ISettingProvider _settingProvider;
        private readonly IDataFilter _dataFilter;
        private readonly BranchBoxCertificateOptions _options;

        public BranchBoxCertificateManager(
            IRepository<BranchBoxLanCertificate, Guid> certificateRepository,
            IRepository<BranchBox, Guid> boxRepository,
            BranchBoxChannelHealthManager channelHealthManager,
            IBranchBoxCertificateIssuer issuer,
            IBranchBoxLanDnsPublisher dnsPublisher,
            IUnitOfWorkManager unitOfWorkManager,
            ISettingProvider settingProvider,
            IDataFilter dataFilter,
            IOptions<BranchBoxCertificateOptions> options)
        {
            _certificateRepository = certificateRepository;
            _boxRepository = boxRepository;
            _channelHealthManager = channelHealthManager;
            _issuer = issuer;
            _dnsPublisher = dnsPublisher;
            _unitOfWorkManager = unitOfWorkManager;
            _settingProvider = settingProvider;
            _dataFilter = dataFilter;
            _options = options.Value;
        }

        public bool IsConfigured => _options.IsConfigured;

        public virtual string GetHostName(BranchBox box) => BranchBoxHostNames.For(box.Id, _options.Zone!);

        /// <summary>
        /// Kutunun çağrısını işler: adı bildirir, kutuda çalışan sertifikayı ve LAN adresini kaydeder,
        /// varsa CSR'ı doğrulayıp kuyruğa alır. Kiracı ve şube bağlamı çağıranındır (kutu kaydı).
        /// Kötü bir CSR istisna değil <see cref="BranchBoxCertificateExchange.RejectionCode"/> üretir:
        /// kutu protokolü hata koduyla devam eder, yeni anahtarla yeniden dener.
        /// </summary>
        public virtual async Task<BranchBoxCertificateExchange> ExchangeAsync(
            BranchBox box,
            string? lanAddress,
            string? reportedThumbprint,
            DateTime? reportedNotAfter,
            string? csrPem)
        {
            var hostName = GetHostName(box);
            var now = Clock.Now;

            var certificate = await _certificateRepository.FirstOrDefaultAsync(x => x.BranchBoxId == box.Id);
            var isNew = certificate == null;
            certificate ??= new BranchBoxLanCertificate(GuidGenerator.Create(), box, hostName);

            certificate.SetHostName(hostName);
            certificate.RecordBoxReport(reportedThumbprint, reportedNotAfter, now);

            string? rejection = null;
            if (lanAddress != null)
            {
                if (BranchBoxCertificateInspector.IsPrivateLanAddress(lanAddress))
                {
                    certificate.RecordLanAddress(lanAddress);
                }
                else
                {
                    rejection = BranchBoxCertificateErrorCodes.LanAddressNotPrivate;
                }
            }

            if (csrPem != null && rejection == null)
            {
                var inspection = csrPem.Length > BranchBoxCertificateConsts.MaxCsrLength
                    ? new BranchBoxCsrInspection(BranchBoxCertificateErrorCodes.CsrInvalid, null)
                    : BranchBoxCertificateInspector.InspectCsr(csrPem, hostName);

                if (inspection.IsValid)
                {
                    if (certificate.Submit(csrPem, inspection.PublicKeySha256!, now))
                    {
                        Logger.LogInformation(
                            "Kutu {BoxId} için yeni sertifika talebi alındı ({HostName}).", box.Id, hostName);
                    }
                }
                else
                {
                    rejection = inspection.ErrorCode;
                    Logger.LogWarning(
                        "Kutu {BoxId} CSR'ı reddedildi: {ErrorCode}.", box.Id, inspection.ErrorCode);
                }
            }

            if (isNew)
            {
                await _certificateRepository.InsertAsync(certificate, autoSave: true);
            }
            else
            {
                await _certificateRepository.UpdateAsync(certificate, autoSave: true);
            }

            // bkz. REST-330 - kanalın hedefi verilmiş son sertifikadır; kutu etkin sertifikasının
            // parmak izini bildirir. Verilmiş ama etkinleşmemiş sertifika böylece gecikme olarak görünür.
            await _channelHealthManager.RecordServedTargetAsync(
                box, BranchBoxChannel.CertificateRotation, certificate.Thumbprint);

            return new BranchBoxCertificateExchange(hostName, certificate, rejection);
        }

        /// <summary>
        /// Worker turu: sırası gelen talepleri verir, geride kalan A kayıtlarını yazar. Her satır
        /// kendi iş biriminde işlenir; biri patlarsa diğerleri etkilenmez.
        /// </summary>
        /// <returns>İşlenen satır sayısı.</returns>
        public virtual async Task<int> ProcessDueAsync(int maxCount = 20, CancellationToken cancellationToken = default)
        {
            if (!_options.IsConfigured)
            {
                return 0;
            }

            var dueIds = await FindDueAsync(maxCount);
            foreach (var id in dueIds)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await ProcessOneAsync(id, cancellationToken);
            }

            return dueIds.Count;
        }

        public virtual async Task ProcessOneAsync(Guid certificateId, CancellationToken cancellationToken = default)
        {
            var work = await LeaseAsync(certificateId);
            if (work == null)
            {
                return;
            }

            if (work.PublishAddress != null)
            {
                await PublishDnsAsync(work, cancellationToken);
            }

            if (work.CsrPem != null)
            {
                await IssueAsync(work, cancellationToken);
            }
        }

        private async Task<List<Guid>> FindDueAsync(int maxCount)
        {
            using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
            using var tenantFilter = _dataFilter.Disable<IMultiTenant>();
            using var unitFilter = _dataFilter.Disable<IMultiOrganizationUnit>();

            var now = Clock.Now;
            var query = await _certificateRepository.GetQueryableAsync();
            var ids = await AsyncExecuter.ToListAsync(query
                .Where(x => x.NextAttemptAt == null || x.NextAttemptAt <= now)
                .Where(x =>
                    (x.LanAddress != null && (x.PublishedLanAddress == null || x.LanAddress != x.PublishedLanAddress)) ||
                    x.RequestStatus == BranchBoxCertificateRequestStatus.Pending ||
                    x.RequestStatus == BranchBoxCertificateRequestStatus.Issuing)
                .OrderBy(x => x.NextAttemptAt)
                .Select(x => x.Id)
                .Take(maxCount));

            await uow.CompleteAsync();
            return ids;
        }

        /// <summary>
        /// Satırı kiralar ve işlenecek işi çıkarır. Kiracı bayrağı kapalıysa hiçbir şey yapılmaz;
        /// talep bekler, bayrak açılınca sürer.
        /// </summary>
        private async Task<CertificateWork?> LeaseAsync(Guid certificateId)
        {
            try
            {
                using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
                using var tenantFilter = _dataFilter.Disable<IMultiTenant>();
                using var unitFilter = _dataFilter.Disable<IMultiOrganizationUnit>();

                var certificate = await _certificateRepository.FindAsync(certificateId);
                if (certificate == null)
                {
                    return null;
                }

                var now = Clock.Now;

                bool enabled;
                using (CurrentTenant.Change(certificate.TenantId))
                {
                    enabled = await _settingProvider.IsTrueAsync(DevicesSettings.CertificatesEnabled);
                }

                var box = await _boxRepository.FindAsync(certificate.BranchBoxId);
                if (!enabled || box == null || !box.Status.IsConnectable())
                {
                    certificate.Defer(now + SkippedRowDeferral);
                    await _certificateRepository.UpdateAsync(certificate, autoSave: true);
                    await uow.CompleteAsync();
                    return null;
                }
                var work = new CertificateWork(certificate.Id, certificate.HostName);

                if (certificate.NeedsDnsPublish)
                {
                    work.PublishAddress = certificate.LanAddress;
                }

                if (certificate.IsIssueDue(now))
                {
                    certificate.BeginIssue(now, _options.IssueLease);
                    work.CsrPem = certificate.CsrPem;
                    work.ExpectedPublicKeySha256 = certificate.CsrPublicKeySha256;
                    await _certificateRepository.UpdateAsync(certificate, autoSave: true);
                }

                await uow.CompleteAsync();
                return work;
            }
            catch (AbpDbConcurrencyException)
            {
                // Başka bir örnek aynı talebi aynı anda kiraladı; o işler.
                return null;
            }
        }

        private async Task IssueAsync(CertificateWork work, CancellationToken cancellationToken)
        {
            BranchBoxIssuedCertificate? issued = null;
            BranchBoxCertificateIssueException? failure = null;

            try
            {
                var csrDer = PemToDer(work.CsrPem!);
                issued = await _issuer.IssueAsync(work.HostName, csrDer, cancellationToken);
            }
            catch (BranchBoxCertificateIssueException ex)
            {
                failure = ex;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failure = new BranchBoxCertificateIssueException(
                    BranchBoxCertificateErrorCodes.IssuanceFailed, isPermanent: false, ex.Message, ex);
            }

            (string Pem, string KeySha, string Thumbprint, DateTime NotBefore, DateTime NotAfter)? accepted = null;
            if (issued != null)
            {
                try
                {
                    accepted = InspectIssued(issued.ChainPem, work);
                }
                catch (BranchBoxCertificateIssueException ex)
                {
                    failure = ex;
                }
            }

            await WriteResultAsync(work, accepted, failure);
        }

        /// <summary>
        /// Otoritenin döndürdüğünü yazmadan önce denetler: yaprak bu CSR'ın anahtarını ve kutunun
        /// adını taşımalı. Tutmayan bir sertifika kutuda asla etkinleşmez; yazmak kutuyu her turda
        /// boşuna indirip reddetmeye iterdi.
        /// </summary>
        private static (string, string, string, DateTime, DateTime) InspectIssued(string chainPem, CertificateWork work)
        {
            if (chainPem.Length > BranchBoxCertificateConsts.MaxCertificateChainLength)
            {
                throw new BranchBoxCertificateIssueException(
                    BranchBoxCertificateErrorCodes.ChainInvalid, isPermanent: false, "Zincir çok büyük.");
            }

            try
            {
                var (leaf, intermediates) = BranchBoxCertificateInspector.ParseChain(chainPem);
                using (leaf)
                {
                    foreach (var intermediate in intermediates)
                    {
                        intermediate.Dispose();
                    }

                    var keySha = BranchBoxCertificateInspector.PublicKeySha256(leaf);
                    if (keySha != work.ExpectedPublicKeySha256)
                    {
                        throw new BranchBoxCertificateIssueException(
                            BranchBoxCertificateErrorCodes.KeyMismatch, isPermanent: false,
                            "Verilen sertifikanın anahtarı CSR'la tutmuyor.");
                    }

                    if (!leaf.MatchesHostname(work.HostName, allowWildcards: false))
                    {
                        throw new BranchBoxCertificateIssueException(
                            BranchBoxCertificateErrorCodes.HostNameMismatch, isPermanent: false,
                            "Verilen sertifika kutunun adını taşımıyor.");
                    }

                    return (chainPem, keySha, leaf.Thumbprint, leaf.NotBefore.ToUniversalTime(),
                        leaf.NotAfter.ToUniversalTime());
                }
            }
            catch (CryptographicException ex)
            {
                throw new BranchBoxCertificateIssueException(
                    BranchBoxCertificateErrorCodes.ChainInvalid, isPermanent: false, ex.Message, ex);
            }
        }

        private async Task WriteResultAsync(
            CertificateWork work,
            (string Pem, string KeySha, string Thumbprint, DateTime NotBefore, DateTime NotAfter)? accepted,
            BranchBoxCertificateIssueException? failure)
        {
            using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
            using var tenantFilter = _dataFilter.Disable<IMultiTenant>();
            using var unitFilter = _dataFilter.Disable<IMultiOrganizationUnit>();

            var certificate = await _certificateRepository.FindAsync(work.CertificateId);

            // Kutu bu arada YENİ bir CSR göndermişse sonuç eskiye aittir; yazılmaz (yeni talep sırada).
            if (certificate == null ||
                certificate.CsrPublicKeySha256 != work.ExpectedPublicKeySha256 ||
                certificate.RequestStatus != BranchBoxCertificateRequestStatus.Issuing)
            {
                await uow.CompleteAsync();
                return;
            }

            if (accepted is { } ok)
            {
                certificate.CompleteIssue(ok.Pem, ok.KeySha, ok.Thumbprint, ok.NotBefore, ok.NotAfter, Clock.Now);
                Logger.LogInformation(
                    "Kutu {BoxId} sertifikası verildi ({HostName}, bitiş {NotAfter:u}).",
                    certificate.BranchBoxId, certificate.HostName, ok.NotAfter);
            }
            else
            {
                certificate.FailIssue(failure!.ErrorCode, failure.IsPermanent, Clock.Now);
                Logger.LogWarning(failure,
                    "Kutu {BoxId} sertifikası verilemedi ({ErrorCode}, deneme {Attempts}, durum {Status}).",
                    certificate.BranchBoxId, failure.ErrorCode, certificate.Attempts, certificate.RequestStatus);
            }

            await _certificateRepository.UpdateAsync(certificate, autoSave: true);
            await uow.CompleteAsync();
        }

        private async Task PublishDnsAsync(CertificateWork work, CancellationToken cancellationToken)
        {
            try
            {
                await _dnsPublisher.PublishAsync(work.HostName, IPAddress.Parse(work.PublishAddress!), cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A kaydı olmadan da sertifika verilebilir; kayıt ertelenip yeniden denenir.
                Logger.LogWarning(ex, "Kutu adı {HostName} için A kaydı yazılamadı.", work.HostName);
                await WithRowAsync(work.CertificateId, certificate =>
                {
                    if (certificate.RequestStatus != BranchBoxCertificateRequestStatus.Issuing)
                    {
                        certificate.Defer(Clock.Now + DnsRetryDelay);
                    }
                });
                return;
            }

            await WithRowAsync(work.CertificateId, certificate =>
            {
                if (certificate.HostName == work.HostName)
                {
                    certificate.MarkLanAddressPublished(work.PublishAddress!, Clock.Now);
                }
            });
        }

        private async Task WithRowAsync(Guid certificateId, Action<BranchBoxLanCertificate> change)
        {
            using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
            using var tenantFilter = _dataFilter.Disable<IMultiTenant>();
            using var unitFilter = _dataFilter.Disable<IMultiOrganizationUnit>();

            var certificate = await _certificateRepository.FindAsync(certificateId);
            if (certificate != null)
            {
                change(certificate);
                await _certificateRepository.UpdateAsync(certificate, autoSave: true);
            }

            await uow.CompleteAsync();
        }

        private static byte[] PemToDer(string pem)
        {
            var fields = PemEncoding.Find(pem);
            return Convert.FromBase64String(pem[fields.Base64Data]);
        }

        private sealed class CertificateWork
        {
            public CertificateWork(Guid certificateId, string hostName)
            {
                CertificateId = certificateId;
                HostName = hostName;
            }

            public Guid CertificateId { get; }

            public string HostName { get; }

            public string? PublishAddress { get; set; }

            public string? CsrPem { get; set; }

            public string? ExpectedPublicKeySha256 { get; set; }
        }
    }
}
