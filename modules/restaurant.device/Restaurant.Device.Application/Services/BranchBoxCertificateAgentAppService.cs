using Microsoft.AspNetCore.Authorization;
using Restaurant.Devices.Certificates;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Shared.Organizations;
using System;
using System.Threading.Tasks;
using Volo.Abp.Auditing;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Settings;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// bkz. REST-331 Faz 4 - kutunun LAN sertifikası ucu.
    ///
    /// <para>
    /// <b>Kapsam kayıttan gelir</b> (rollout ucu gibi): kutu, kiracı ve şube isteğin içeriğinden
    /// değil kutu kaydından çözülür. Sertifika zinciri gizli değildir (Certificate Transparency'de
    /// zaten yayımlanır), ama kutunun LAN adresi ve talep durumu kimlik doğrulanmadan dönmez.
    /// </para>
    ///
    /// <para>
    /// Erişim seviyesi <c>Connectable</c>: aktivasyon bekleyen kutunun terminalleri de ona TLS ile
    /// bağlanır; sertifikası süresi dolan bir kutu aktivasyonu da tamamlayamaz.
    /// </para>
    /// </summary>
    [AllowAnonymous]
    [DisableAuditing]
    public class BranchBoxCertificateAgentAppService : AppService, IBranchBoxCertificateAgentAppService
    {
        private readonly BranchBoxManager _boxManager;
        private readonly BranchBoxCertificateManager _certificateManager;
        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly IDataFilter _dataFilter;

        public BranchBoxCertificateAgentAppService(
            BranchBoxManager boxManager,
            BranchBoxCertificateManager certificateManager,
            IRepository<BranchBox, Guid> boxRepository,
            IDataFilter dataFilter)
        {
            _boxManager = boxManager;
            _certificateManager = certificateManager;
            _boxRepository = boxRepository;
            _dataFilter = dataFilter;
        }

        public async Task<BranchBoxCertificateExchangeResponseDto> ExchangeAsync(BranchBoxCertificateExchangeRequestDto input)
        {
            if (input.ProtocolVersion != BranchBoxCertificateConsts.ProtocolVersion)
            {
                return NotAccepted(isRevoked: false);
            }

            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var box = await _boxRepository.FindAsync(input.BoxId);
                if (box == null)
                {
                    return NotAccepted(isRevoked: false);
                }

                if (box.Status == BranchBoxStatus.Revoked)
                {
                    return NotAccepted(isRevoked: true);
                }

                if (!await _boxManager.ValidateCredentialAsync(box.Id, input.Credential, BranchBoxAccessLevel.Connectable))
                {
                    return NotAccepted(isRevoked: false);
                }

                using (CurrentTenant.Change(box.TenantId))
                {
                    var response = new BranchBoxCertificateExchangeResponseDto
                    {
                        Accepted = true,
                        ProtocolVersion = BranchBoxCertificateConsts.ProtocolVersion,
                        ServerTime = Clock.Now,
                        IsEnabled = _certificateManager.IsConfigured &&
                                    await SettingProvider.IsTrueAsync(DevicesSettings.CertificatesEnabled)
                    };

                    // Kapalı kanal ad da dönmez: kutu kapalıyken anahtar üretip CSR hazırlamamalı.
                    if (!response.IsEnabled)
                    {
                        return response;
                    }

                    var exchange = await _certificateManager.ExchangeAsync(
                        box, input.LanAddress, input.CurrentThumbprint, input.CurrentNotAfter, input.CsrPem);

                    var certificate = exchange.Certificate;
                    response.HostName = exchange.HostName;
                    response.RequestStatus = certificate.RequestStatus;
                    response.RequestPublicKeySha256 = certificate.CsrPublicKeySha256;
                    response.ErrorCode = exchange.RejectionCode ?? certificate.ErrorCode;

                    if (certificate.HasIssuedCertificateForCurrentRequest)
                    {
                        response.CertificateChainPem = certificate.CertificateChainPem;
                        response.Thumbprint = certificate.Thumbprint;
                        response.NotAfter = certificate.NotAfter;
                    }

                    return response;
                }
            }
        }

        private BranchBoxCertificateExchangeResponseDto NotAccepted(bool isRevoked) =>
            new()
            {
                Accepted = false,
                IsRevoked = isRevoked,
                ProtocolVersion = BranchBoxCertificateConsts.ProtocolVersion,
                ServerTime = Clock.Now
            };
    }
}
