using Microsoft.AspNetCore.Authorization;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Permissions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;

namespace Restaurant.Shared.Services
{
    /// <summary>
    /// bkz. REST-281 - şube kutusu kayıt defteri. İş kuralları <see cref="SiteControllerBoxManager"/>
    /// içinde; bu servis ince kalır.
    /// </summary>
    public class SiteControllerBoxAppService : AppService, ISiteControllerBoxAppService
    {
        private readonly SiteControllerBoxManager _boxManager;
        private readonly IRepository<SiteControllerBox, Guid> _boxRepository;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly IDataFilter _dataFilter;

        public SiteControllerBoxAppService(
            SiteControllerBoxManager boxManager,
            IRepository<SiteControllerBox, Guid> boxRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            IDataFilter dataFilter)
        {
            _boxManager = boxManager;
            _boxRepository = boxRepository;
            _organizationUnitRepository = organizationUnitRepository;
            _dataFilter = dataFilter;
        }

        [Authorize(Policy = SharedPermissions.SiteControllers.Default)]
        public async Task<List<SiteControllerBoxDto>> GetListAsync()
        {
            // Kutu listesi şubeler ARASI bir yönetim görünümüdür: yönetici aktif şubesini
            // değiştirmeden tüm kutuları görebilmeli, aksi hâlde "hangi şube çevrimdışı" sorusu
            // şube şube dolaşmadan cevaplanamazdı. Kiracı sınırı korunur.
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var boxes = await _boxRepository.GetListAsync();

                var dtos = new List<SiteControllerBoxDto>();
                foreach (var box in boxes.OrderBy(b => b.Name))
                {
                    dtos.Add(await MapToDtoAsync(box));
                }

                return dtos;
            }
        }

        [Authorize(Policy = SharedPermissions.SiteControllers.Default)]
        public async Task<SiteControllerBoxDto> GetAsync(Guid id)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                return await MapToDtoAsync(await _boxRepository.GetAsync(id));
            }
        }

        [Authorize(Policy = SharedPermissions.SiteControllers.Create)]
        public async Task<SiteControllerBoxDto> CreateAsync(CreateSiteControllerBoxDto input)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var box = await _boxManager.CreateAsync(input.OrganizationUnitId, input.Name);
                return await MapToDtoAsync(box);
            }
        }

        [Authorize(Policy = SharedPermissions.SiteControllers.Update)]
        public async Task<SiteControllerBoxDto> UpdateAsync(Guid id, UpdateSiteControllerBoxDto input)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var box = await _boxRepository.GetAsync(id);
                box.SetName(input.Name);
                await _boxRepository.UpdateAsync(box, autoSave: true);

                return await MapToDtoAsync(box);
            }
        }

        [Authorize(Policy = SharedPermissions.SiteControllers.ManageCredentials)]
        public async Task<SiteControllerSecretDto> IssueEnrollmentTokenAsync(Guid id)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var token = await _boxManager.IssueEnrollmentTokenAsync(id);

                return new SiteControllerSecretDto
                {
                    BoxId = id,
                    Secret = token,
                    ExpiresAt = Clock.Now.Add(SiteControllerBoxManager.DefaultEnrollmentTokenLifetime)
                };
            }
        }

        [Authorize(Policy = SharedPermissions.SiteControllers.ManageCredentials)]
        public async Task<SiteControllerSecretDto> RotateCredentialAsync(Guid id)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var credential = await _boxManager.RotateCredentialAsync(id);

                return new SiteControllerSecretDto { BoxId = id, Secret = credential };
            }
        }

        [Authorize(Policy = SharedPermissions.SiteControllers.Revoke)]
        public async Task<SiteControllerBoxDto> RevokeAsync(Guid id, RevokeSiteControllerBoxDto input)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var box = await _boxManager.RevokeAsync(id, input.Reason);
                return await MapToDtoAsync(box);
            }
        }

        /* ========================================
         * KUTUNUN ÇAĞIRDIĞI UÇ NOKTALAR
         * ======================================== */

        /// <summary>
        /// Kutu provizyonu. Kullanıcı izni ARANMAZ — çağıran bir kullanıcı değil, sahadaki kutudur
        /// ve elindeki tek kullanımlık token'la kendini tanıtır. Token yanlışsa veya tüketilmişse
        /// istisna fırlar.
        /// </summary>
        [AllowAnonymous]
        public async Task<SiteControllerSecretDto> EnrollAsync(EnrollSiteControllerBoxDto input)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var (box, credential) = await _boxManager.EnrollAsync(input.BoxId, input.EnrollmentToken);

                return new SiteControllerSecretDto { BoxId = box.Id, Secret = credential };
            }
        }

        /// <summary>
        /// Kutunun sağlık bildirimi. Kimlik doğrulama kutu sırrıyla yapılır; sır tutmuyorsa istek
        /// sessizce reddedilir (Accepted=false), istisna fırlatılmaz — kutu bunu bir hata gibi
        /// değil, "bulut beni tanımıyor" sinyali olarak işlemelidir (bkz. ADR.md → revoke).
        /// </summary>
        [AllowAnonymous]
        public async Task<SiteControllerHeartbeatResultDto> HeartbeatAsync(SiteControllerHeartbeatDto input)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var box = await _boxRepository.FindAsync(input.BoxId);

                if (box == null)
                {
                    return NotAccepted(isRevoked: false);
                }

                if (box.Status == SiteControllerBoxStatus.Revoked)
                {
                    // İptal edilmiş kutuya bunu AÇIKÇA söylüyoruz: kutu "ulaşamıyorum" ile
                    // "tanınmıyorum" durumlarını ayırt edebilmeli.
                    return NotAccepted(isRevoked: true);
                }

                if (!await _boxManager.ValidateCredentialAsync(input.BoxId, input.Credential))
                {
                    return NotAccepted(isRevoked: false);
                }

                await _boxManager.RecordHeartbeatAsync(
                    input.BoxId,
                    input.Version,
                    input.OperatingSystem,
                    input.QueueDepth,
                    input.TerminalCount,
                    input.LastErrorSummary);

                return new SiteControllerHeartbeatResultDto
                {
                    Accepted = true,
                    IsRevoked = false,
                    ServerTime = Clock.Now
                };
            }
        }

        private SiteControllerHeartbeatResultDto NotAccepted(bool isRevoked)
        {
            return new SiteControllerHeartbeatResultDto
            {
                Accepted = false,
                IsRevoked = isRevoked,
                ServerTime = Clock.Now
            };
        }

        private async Task<SiteControllerBoxDto> MapToDtoAsync(SiteControllerBox box)
        {
            var dto = ObjectMapper.Map<SiteControllerBox, SiteControllerBoxDto>(box);

            dto.IsOnline = box.IsOnline(Clock.Now, SiteControllerConsts.DefaultOfflineThreshold);

            var organizationUnit = await _organizationUnitRepository.FindAsync(box.OrganizationUnitId);
            dto.OrganizationUnitName = organizationUnit?.DisplayName;

            return dto;
        }
    }
}
