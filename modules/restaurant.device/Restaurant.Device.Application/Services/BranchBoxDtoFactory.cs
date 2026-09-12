using Restaurant.Devices;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Entities;
using Restaurant.Shared.Organizations;
using System;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.ObjectMapping;
using Volo.Abp.Timing;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// bkz. REST-322 - kutu DTO'sunun tek kurulum yeri.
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
        private readonly IClock _clock;

        public BranchBoxDtoFactory(
            IObjectMapper<DevicesApplicationModule> objectMapper,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            BranchOperationStateManager branchOperationStateManager,
            IClock clock)
        {
            _objectMapper = objectMapper;
            _organizationUnitRepository = organizationUnitRepository;
            _branchOperationStateManager = branchOperationStateManager;
            _clock = clock;
        }

        public virtual async Task<BranchBoxDto> CreateAsync(BranchBox box)
        {
            var dto = _objectMapper.Map<BranchBox, BranchBoxDto>(box);

            dto.IsOnline = box.IsOnline(_clock.Now, BranchBoxConsts.DefaultOfflineThreshold);

            var organizationUnit = await _organizationUnitRepository.FindAsync(box.OrganizationUnitId);
            dto.OrganizationUnitName = organizationUnit?.DisplayName;

            // bkz. REST-321 - şubenin durumu kutu kaydında DEĞİL BranchOperationState'te. İkisi
            // ayrışabilir (kurtarma bekleyen şube, sahipsiz aktif kutu) ve yönetim ekranı tam da
            // o ayrışmayı görmek zorunda.
            var state = await _branchOperationStateManager.FindAsync(box.OrganizationUnitId);
            dto.IsBranchAuthorityHeld = state?.ActiveBranchBoxId == box.Id;
            dto.IsCutoverLocked = state?.IsCutoverLocked ?? false;
            dto.IsRecoveryRequired = state?.IsRecoveryRequired ?? false;
            dto.RecoveryRequiredAt = state?.RecoveryRequiredAt;
            dto.RecoveryReason = state?.RecoveryReason;

            return dto;
        }
    }
}
