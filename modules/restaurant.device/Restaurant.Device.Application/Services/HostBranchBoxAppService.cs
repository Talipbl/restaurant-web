using Microsoft.AspNetCore.Authorization;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Permissions;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Auditing;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// bkz. REST-322 - şube kutusunun <b>host</b> yüzeyi: envanter, provizyon, teşhis ve geçişin
    /// yürütülmesi.
    ///
    /// <para>
    /// <b>Neden ayrı bir servis:</b> host kullanıcısının <c>TenantId</c>'si null olduğu için
    /// kiracının kutu kaydını ABP'nin kiracı filtresi gizler — yani host bu akışı REST-281'den
    /// beri hiç yürütemiyordu. Bu bilinçli bir karar değildi; kutu "kiracının şubesinde çalışır"
    /// diye izinler kiracıya konmuş, "kutuyu kim kuruyor" sorusu hiç sorulmamıştı.
    /// </para>
    ///
    /// <para>
    /// <b>Filtre kapatma deseni:</b> kutu KAYDINI bulmak için kiracı filtresi kapatılır, sonra
    /// iş <c>CurrentTenant.Change(box.TenantId)</c> bloğunda yapılır. Filtreyi kapalı bırakıp iş
    /// yapmak, kiracıya ait ikincil okumaların (şube adı, BranchOperationState) yanlış kiracıdan
    /// gelmesi demek olurdu.
    /// </para>
    ///
    /// <para>
    /// Bu servisin controller'ı kutunun HTTP beyaz listesine <b>girmez</b> (kabul kriteri 9):
    /// host yönetimi şube LAN'ına açılacak bir yüzey değildir.
    /// </para>
    /// </summary>
    public class HostBranchBoxAppService : AppService, IHostBranchBoxAppService
    {
        private readonly BranchBoxManager _boxManager;
        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly IRepository<BranchBoxLifecycleAuditLog, Guid> _lifecycleAuditRepository;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly BranchBoxDtoFactory _dtoFactory;
        private readonly IDataFilter _dataFilter;
        private readonly ICurrentTenant _currentTenant;

        public HostBranchBoxAppService(
            BranchBoxManager boxManager,
            IRepository<BranchBox, Guid> boxRepository,
            IRepository<BranchBoxLifecycleAuditLog, Guid> lifecycleAuditRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            BranchBoxDtoFactory dtoFactory,
            IDataFilter dataFilter,
            ICurrentTenant currentTenant)
        {
            _boxManager = boxManager;
            _boxRepository = boxRepository;
            _lifecycleAuditRepository = lifecycleAuditRepository;
            _organizationUnitRepository = organizationUnitRepository;
            _dtoFactory = dtoFactory;
            _dataFilter = dataFilter;
            _currentTenant = currentTenant;
        }

        /// <summary>
        /// Bütün kiracıların kutuları (kabul kriteri 1). Kiracı filtresi burada <b>kontrollü</b>
        /// biçimde kapatılır; her kutunun DTO'su kendi kiracı bağlamında kurulur.
        /// </summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Default)]
        public async Task<List<BranchBoxDto>> GetListAsync()
        {
            using (_dataFilter.Disable<IMultiTenant>())
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var boxes = await _boxRepository.GetListAsync();

                var dtos = new List<BranchBoxDto>();
                foreach (var box in boxes.OrderBy(b => b.Name))
                {
                    using (_currentTenant.Change(box.TenantId))
                    {
                        dtos.Add(await _dtoFactory.CreateAsync(box));
                    }
                }

                return dtos;
            }
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Default)]
        public async Task<BranchBoxDto> GetAsync(Guid id)
        {
            var box = await FindAcrossTenantsAsync(id);

            using (_currentTenant.Change(box.TenantId))
            {
                return await _dtoFactory.CreateAsync(box);
            }
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Create)]
        public async Task<BranchBoxDto> CreateAsync(HostCreateBranchBoxDto input)
        {
            // Kayıt hangi KİRACININ şubesinde açılıyorsa o kiracının bağlamında açılır; aksi
            // hâlde satır TenantId'siz (host'a ait) doğar ve hiçbir kiracı onu göremez.
            using (_currentTenant.Change(input.TenantId))
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var box = await _boxManager.CreateAsync(input.OrganizationUnitId, input.Name);

                return await _dtoFactory.CreateAsync(box);
            }
        }

        /// <summary>
        /// Kiracının şubeleri, o kiracının bağlamında okunur. Kiracının kendi OU ucunu
        /// <c>__tenant</c> başlığıyla çağırmak host'ta çalışmaz: oturum açmış kullanıcının kiracısı
        /// (host = null) çözümleme zincirinde önce gelir ve başlığı ezer.
        /// </summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Create)]
        public async Task<List<BranchBoxOrganizationUnitLookupDto>> GetTenantOrganizationUnitsAsync(Guid tenantId)
        {
            using (_currentTenant.Change(tenantId))
            {
                var units = await _organizationUnitRepository.GetListAsync();

                return ObjectMapper.Map<List<OrganizationUnit>, List<BranchBoxOrganizationUnitLookupDto>>(
                    units.OrderBy(u => u.Code).ToList());
            }
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Update)]
        public async Task<BranchBoxDto> UpdateAsync(Guid id, UpdateBranchBoxDto input)
        {
            return await WithBoxAsync(id, async box =>
            {
                box.SetName(input.Name);
                await _boxRepository.UpdateAsync(box, autoSave: true);

                return await _dtoFactory.CreateAsync(box);
            });
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.ManageCredentials)]
        [DisableAuditing]
        public async Task<BranchBoxSecretDto> IssueEnrollmentTokenAsync(Guid id)
        {
            return await WithBoxAsync(id, async box =>
            {
                var token = await _boxManager.IssueEnrollmentTokenAsync(box.Id);

                return new BranchBoxSecretDto
                {
                    BoxId = box.Id,
                    Secret = token,
                    ExpiresAt = Clock.Now.Add(BranchBoxManager.DefaultEnrollmentTokenLifetime)
                };
            });
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.ManageCredentials)]
        [DisableAuditing]
        public async Task<BranchBoxSecretDto> RotateCredentialAsync(Guid id)
        {
            return await WithBoxAsync(id, async box =>
            {
                var credential = await _boxManager.RotateCredentialAsync(box.Id);

                return new BranchBoxSecretDto { BoxId = box.Id, Secret = credential };
            });
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Revoke)]
        public async Task<BranchBoxDto> RevokeAsync(Guid id, RevokeBranchBoxDto input)
        {
            return await WithBoxAsync(id, async box =>
                await _dtoFactory.CreateAsync(await _boxManager.RevokeAsync(box.Id, input.Reason)));
        }

        /// <summary>
        /// bkz. REST-319/321/322 - şubenin yazma otoritesini kutuya devreder.
        ///
        /// <para>
        /// Aktivasyonun kendisi <see cref="BranchBoxManager"/>'da; <b>kiracı onayının
        /// tüketilmesi</b> Sync modülündedir (<c>BranchBootstrapAppService.ActivateAsync</c>)
        /// çünkü onay kaydı orada yaşar. Bu uç, onay sözleşmesi yazılmadan önce eklenen doğrudan
        /// yolun karşılığıdır ve <b>onay gerektirmeyen tek durum</b> için durur: kutu hiç
        /// bootstrap'a tabi değilse (rollout bayrağı kapalı) ortada bir geçiş yoktur.
        /// </para>
        /// </summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Activate)]
        public async Task<BranchBoxDto> ActivateAsync(Guid id)
        {
            return await WithBoxAsync(id, async box =>
                await _dtoFactory.CreateAsync(await _boxManager.ActivateAsync(box.Id)));
        }

        /// <summary>
        /// bkz. REST-321 - acil iptal: onaysız müdahale, ayrı izin, zorunlu gerekçe. Şubeyi
        /// kurtarma bekler hâle getirir ama <b>tek başına şubeyi durdurmaz</b>.
        /// </summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.EmergencyRevoke)]
        public async Task<BranchBoxDto> EmergencyRevokeAsync(Guid id, RevokeBranchBoxDto input)
        {
            return await WithBoxAsync(id, async box =>
                await _dtoFactory.CreateAsync(await _boxManager.EmergencyRevokeAsync(box.Id, input.Reason)));
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.CompleteRecovery)]
        public async Task<BranchBoxDto> CompleteRecoveryAsync(Guid id, RevokeBranchBoxDto input)
        {
            return await WithBoxAsync(id, async box =>
            {
                await _boxManager.CompleteRecoveryAsync(box.Id, input.Reason);

                return await _dtoFactory.CreateAsync(await _boxRepository.GetAsync(box.Id));
            });
        }

        /// <summary>
        /// bkz. REST-321 - şubenin sahipliğini değiştiren operasyonların izi; reddedilen
        /// denemeler dâhil.
        /// </summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Default)]
        public async Task<List<BranchBoxLifecycleAuditLogDto>> GetLifecycleAuditLogsAsync(Guid id)
        {
            var box = await FindAcrossTenantsAsync(id);

            using (_currentTenant.Change(box.TenantId))
            {
                var logs = await _lifecycleAuditRepository.GetListAsync(x => x.BranchBoxId == id);

                return logs
                    .OrderByDescending(x => x.CreationTime)
                    .Select(ObjectMapper.Map<BranchBoxLifecycleAuditLog, BranchBoxLifecycleAuditLogDto>)
                    .ToList();
            }
        }

        /// <summary>
        /// Kutuyu kiracı filtresi kapalıyken bulur, sonra işi kutunun KENDİ kiracı bağlamında
        /// yapar. Deseni tek yerde tutuyoruz: her uçta elle yazılsaydı bir yerde
        /// <c>CurrentTenant.Change</c> unutulur ve ikincil okumalar sessizce yanlış kiracıdan
        /// gelirdi.
        /// </summary>
        private async Task<TResult> WithBoxAsync<TResult>(Guid boxId, Func<BranchBox, Task<TResult>> action)
        {
            var box = await FindAcrossTenantsAsync(boxId);

            using (_currentTenant.Change(box.TenantId))
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                return await action(box);
            }
        }

        private async Task<BranchBox> FindAcrossTenantsAsync(Guid boxId)
        {
            using (_dataFilter.Disable<IMultiTenant>())
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                return await _boxRepository.GetAsync(boxId);
            }
        }
    }
}
