using Restaurant.Devices;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Entities;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.ObjectMapping;
using Volo.Abp.Timing;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// Kutu DTO'sunun tek kurulum yeri.
    ///
    /// <para>
    /// Kiracı ve host yüzeyleri AYRI uygulama servisleridir (yetkilendirmeleri farklı), ama
    /// gösterdikleri kutu <b>aynı</b> kutudur. Eşlemeyi iki yerde tutmak, zamanla iki yüzeyin
    /// farklı şeyler göstermesi demek olurdu — üstelik ayrım tam da "şube neden yazamıyor"
    /// sorusunun cevabında, yani en çok güvenilen yerde ortaya çıkardı.
    /// </para>
    /// </summary>
    public class BranchBoxDtoFactory : ITransientDependency
    {
        private readonly IObjectMapper<DevicesApplicationModule> _objectMapper;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly BranchOperationStateManager _branchOperationStateManager;
        private readonly IRepository<BranchBoxLanCertificate, Guid> _certificateRepository;
        private readonly IClock _clock;

        public BranchBoxDtoFactory(
            IObjectMapper<DevicesApplicationModule> objectMapper,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            BranchOperationStateManager branchOperationStateManager,
            IRepository<BranchBoxLanCertificate, Guid> certificateRepository,
            IClock clock)
        {
            _objectMapper = objectMapper;
            _organizationUnitRepository = organizationUnitRepository;
            _branchOperationStateManager = branchOperationStateManager;
            _certificateRepository = certificateRepository;
            _clock = clock;
        }

        /// <param name="showTerminalAddresses">
        /// Kiracı yüzeyi, kullanıcının erişemediği şubenin kutusu için false verir: terminal adresi
        /// şubenin iç ağını gösterir.
        /// </param>
        public virtual async Task<BranchBoxDto> CreateAsync(BranchBox box, bool showTerminalAddresses = true)
        {
            var dto = _objectMapper.Map<BranchBox, BranchBoxDto>(box);

            dto.IsOnline = box.IsOnline(_clock.Now, BranchBoxConsts.DefaultOfflineThreshold);

            var organizationUnit = await _organizationUnitRepository.FindAsync(box.OrganizationUnitId);
            dto.OrganizationUnitName = organizationUnit?.DisplayName;

            // Şubenin durumu kutu kaydında DEĞİL BranchOperationState'te. İkisi
            // ayrışabilir (kurtarma bekleyen şube, sahipsiz aktif kutu) ve yönetim ekranı tam da
            // o ayrışmayı görmek zorunda.
            var state = await _branchOperationStateManager.FindAsync(box.OrganizationUnitId);
            dto.IsBranchAuthorityHeld = state?.ActiveBranchBoxId == box.Id;
            dto.IsCutoverLocked = state?.IsCutoverLocked ?? false;
            dto.IsRecoveryRequired = state?.IsRecoveryRequired ?? false;
            dto.RecoveryRequiredAt = state?.RecoveryRequiredAt;
            dto.RecoveryReason = state?.RecoveryReason;

            if (showTerminalAddresses)
            {
                dto.TerminalAddresses = await GetTerminalAddressesAsync(box);
            }

            return dto;
        }

        /// <summary>
        /// Yönetilen sertifika varsa terminal onun adıyla bağlanır; IP ile açılan adres sertifika
        /// uyarısı verir. Port bilinmiyorsa adres kurulamaz ve liste boş döner.
        /// </summary>
        private async Task<List<string>> GetTerminalAddressesAsync(BranchBox box)
        {
            if (box.ReportedLanPort is not { } port)
            {
                return new List<string>();
            }

            var certificate = await _certificateRepository.FindAsync(x => x.BranchBoxId == box.Id);
            var hosts = certificate is { CertificateChainPem: not null } && certificate.NotAfter > _clock.Now
                ? new[] { certificate.HostName }
                : box.GetReportedLanAddresses();

            return hosts.Select(host => $"https://{host}:{port}/app").ToList();
        }
    }
}
