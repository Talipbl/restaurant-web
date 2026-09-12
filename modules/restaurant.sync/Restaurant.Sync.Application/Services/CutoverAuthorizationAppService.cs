using Microsoft.AspNetCore.Authorization;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Permissions;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Users;

namespace Restaurant.Sync.Application.Services
{
    /// <summary>
    /// bkz. REST-322 - cutover onayının <b>kiracı</b> ucu.
    ///
    /// <para>
    /// Kiracının geçiş akışındaki tek yazma yetkisi budur: şubesinin yazmaya kapanmasına ve
    /// yazma otoritesinin kutuya devrine izin verir. Yürütme (paket üretimi, aktivasyon) host
    /// tarafındadır — kurulumu yapan ve arızayı çözen taraf odur.
    /// </para>
    ///
    /// <para>
    /// <b>İzin kiracı genelinde, yetki şube kapsamında:</b> ABP'nin izin modeli izni şubeye
    /// daraltamadığı için şube kontrolü domain'de yapılır
    /// (<see cref="CutoverAuthorizationManager.ApproveAsync"/>). Onayı veren, günü kapatan şube
    /// müdürüdür ve başka şubenin kutusuna onay verememelidir (kabul kriteri 2).
    /// </para>
    /// </summary>
    public class CutoverAuthorizationAppService : AppService, ICutoverAuthorizationAppService
    {
        private readonly CutoverAuthorizationManager _authorizationManager;
        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly IDataFilter _dataFilter;
        private readonly ICurrentUser _currentUser;

        public CutoverAuthorizationAppService(
            CutoverAuthorizationManager authorizationManager,
            IRepository<BranchBox, Guid> boxRepository,
            IDataFilter dataFilter,
            ICurrentUser currentUser)
        {
            _authorizationManager = authorizationManager;
            _boxRepository = boxRepository;
            _dataFilter = dataFilter;
            _currentUser = currentUser;
        }

        /// <summary>
        /// Şubesi için geçiş onayı verir. Şube kutunun KAYDINDAN okunur, istekten değil: aksi
        /// hâlde erişilebilir bir şube adı verilerek başka şubenin kutusuna onay üretilebilirdi
        /// (kabul kriteri 3).
        /// </summary>
        [Authorize(Policy = DevicesPermissions.BranchBoxes.ApproveCutover)]
        public async Task<CutoverAuthorizationDto> ApproveAsync(ApproveCutoverDto input)
        {
            BranchBox box;
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                // Kiracı filtresi AÇIK: başka kiracının kutusu zaten bulunamaz.
                box = await _boxRepository.GetAsync(input.BoxId);
            }

            var authorization = await _authorizationManager.ApproveAsync(
                box.OrganizationUnitId, box.Id, _currentUser.GetId());

            return MapToDto(authorization);
        }

        /// <summary>
        /// Verilmiş onayı geri alır. Tüketilmiş onay geri alınamaz; hâlihazırda kilitli bir
        /// şubenin çıkış yolu <c>abort-cutover</c>'dır (bkz. REST-321).
        /// </summary>
        [Authorize(Policy = DevicesPermissions.BranchBoxes.RevokeCutoverApproval)]
        public async Task<CutoverAuthorizationDto> RevokeAsync(Guid id, RevokeCutoverApprovalDto input)
        {
            return MapToDto(await _authorizationManager.RevokeAsync(id, input.Reason));
        }

        /// <summary>Kutunun onay geçmişi; yeniden eskiye sıralı.</summary>
        [Authorize(Policy = DevicesPermissions.BranchBoxes.Default)]
        public async Task<List<CutoverAuthorizationDto>> GetListForBoxAsync(Guid boxId)
        {
            var list = await _authorizationManager.GetListForBoxAsync(boxId);

            return list.Select(MapToDto).ToList();
        }

        /// <summary>Kutunun açık onayı; yoksa null. Yönetim ekranı "onay verildi mi" sorusunu buradan cevaplar.</summary>
        [Authorize(Policy = DevicesPermissions.BranchBoxes.Default)]
        public async Task<CutoverAuthorizationDto?> GetOpenForBoxAsync(Guid boxId)
        {
            var authorization = await _authorizationManager.FindOpenAsync(boxId);

            return authorization == null ? null : MapToDto(authorization);
        }

        private static CutoverAuthorizationDto MapToDto(BranchBoxCutoverAuthorization authorization)
        {
            return new CutoverAuthorizationDto
            {
                Id = authorization.Id,
                OrganizationUnitId = authorization.OrganizationUnitId,
                BranchBoxId = authorization.BranchBoxId,
                ApprovedByUserId = authorization.ApprovedByUserId,
                ApprovedAt = authorization.ApprovedAt,
                ExpiresAt = authorization.ExpiresAt,
                BoundPackageId = authorization.BoundPackageId,
                BoundAt = authorization.BoundAt,
                ConsumedAt = authorization.ConsumedAt,
                RevokedAt = authorization.RevokedAt,
                RevokeReason = authorization.RevokeReason,
                IsOpen = authorization.IsOpen
            };
        }
    }
}
