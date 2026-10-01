using Microsoft.AspNetCore.Authorization;
using Restaurant.Devices.Certificates;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Permissions;
using Restaurant.Shared.Organizations;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// bkz. REST-331 Faz 5/6 - kiracının kutu sertifikası özeti. Kiracı filtresi açık kalır; şube
    /// filtresi kutu listesindeki gibi kapatılır (kiracı yöneticisi bütün şubelerinin kutusunu görür).
    /// </summary>
    [Authorize(Policy = DevicesPermissions.BranchBoxes.Default)]
    public class BranchBoxCertificateAppService : AppService, IBranchBoxCertificateAppService
    {
        private readonly IRepository<BranchBoxLanCertificate, Guid> _certificateRepository;
        private readonly IDataFilter _dataFilter;

        public BranchBoxCertificateAppService(
            IRepository<BranchBoxLanCertificate, Guid> certificateRepository,
            IDataFilter dataFilter)
        {
            _certificateRepository = certificateRepository;
            _dataFilter = dataFilter;
        }

        public async Task<BranchBoxCertificateSummaryDto?> GetAsync(Guid branchBoxId)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var certificate = await _certificateRepository.FirstOrDefaultAsync(x => x.BranchBoxId == branchBoxId);
                if (certificate == null)
                {
                    return null;
                }

                var dto = ObjectMapper.Map<BranchBoxLanCertificate, BranchBoxCertificateSummaryDto>(certificate);
                dto.Health = certificate.EvaluateHealth(Clock.Now);
                return dto;
            }
        }
    }

    /// <summary>
    /// bkz. REST-331 Faz 5/6 - filonun sertifika görünümü. Sıralama en acil durum başta
    /// (<see cref="BranchBoxCertificateHealth"/> değeri), sonra kutunun sunduğu sertifikanın bitişi.
    ///
    /// <para>
    /// Durum okuma anında hesaplanır (REST-330 kanal durumu gibi): bitişe kalan süre zamanla
    /// değişir, saklanan bir durum bayatlardı. Bu yüzden süzme/sıralama bellekte yapılır; satır
    /// kutu başına tek olduğu için filo boyutuyla sınırlıdır.
    /// </para>
    /// </summary>
    [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Default)]
    public class HostBranchBoxCertificateAppService : AppService, IHostBranchBoxCertificateAppService
    {
        private static readonly BranchBoxCertificateHealth[] ProblemStates =
        {
            BranchBoxCertificateHealth.NotActivated,
            BranchBoxCertificateHealth.ExpiringSoon,
            BranchBoxCertificateHealth.Failed,
            BranchBoxCertificateHealth.Expired
        };

        private readonly IRepository<BranchBoxLanCertificate, Guid> _certificateRepository;
        private readonly IDataFilter _dataFilter;

        public HostBranchBoxCertificateAppService(
            IRepository<BranchBoxLanCertificate, Guid> certificateRepository,
            IDataFilter dataFilter)
        {
            _certificateRepository = certificateRepository;
            _dataFilter = dataFilter;
        }

        public async Task<PagedResultDto<HostBranchBoxCertificateDto>> GetListAsync(GetHostBranchBoxCertificatesDto input)
        {
            using (_dataFilter.Disable<IMultiTenant>())
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var rows = input.TenantId is { } tenantId
                    ? await _certificateRepository.GetListAsync(x => x.TenantId == tenantId)
                    : await _certificateRepository.GetListAsync();

                var now = Clock.Now;
                var items = rows
                    .Select(x => ToDto(x, now))
                    .Where(x => !input.OnlyProblems || ProblemStates.Contains(x.Health))
                    .OrderByDescending(x => x.Health)
                    .ThenBy(x => x.ReportedNotAfter ?? DateTime.MaxValue)
                    .ToList();

                return new PagedResultDto<HostBranchBoxCertificateDto>(
                    items.Count,
                    items.Skip(input.SkipCount).Take(Math.Min(input.MaxResultCount, 200)).ToList());
            }
        }

        public async Task<HostBranchBoxCertificateDto?> GetAsync(Guid branchBoxId)
        {
            using (_dataFilter.Disable<IMultiTenant>())
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var certificate = await _certificateRepository.FirstOrDefaultAsync(x => x.BranchBoxId == branchBoxId);
                return certificate == null ? null : ToDto(certificate, Clock.Now);
            }
        }

        private HostBranchBoxCertificateDto ToDto(BranchBoxLanCertificate certificate, DateTime now)
        {
            var dto = ObjectMapper.Map<BranchBoxLanCertificate, HostBranchBoxCertificateDto>(certificate);
            dto.Health = certificate.EvaluateHealth(now);
            return dto;
        }
    }
}
