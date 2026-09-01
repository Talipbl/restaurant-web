using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// <see cref="BranchOperationState"/>'in tek yazma/okuma yolu. Dondurma/çözme yalnızca sayım
    /// akışından çağrılmalıdır; bu sınıf bilinçli olarak bir AppService/Controller'a bağlanmaz -
    /// genel bir "şubeyi dondur" ucu YOKTUR.
    /// </summary>
    public class BranchOperationStateManager : DomainService, IBranchOperationGuard
    {
        private readonly IRepository<BranchOperationState, Guid> _repository;

        public BranchOperationStateManager(IRepository<BranchOperationState, Guid> repository)
        {
            _repository = repository;
        }

        public virtual async Task<bool> IsStockFrozenAsync(Guid organizationUnitId)
        {
            var state = await _repository.FindAsync(organizationUnitId);
            return state?.IsStockFrozen ?? false;
        }

        public virtual async Task EnsureStockOperationsAllowedAsync(Guid organizationUnitId)
        {
            var state = await _repository.FindAsync(organizationUnitId);

            if (state is { IsStockFrozen: true })
            {
                // "net hata kodu: hangi şube, hangi sayım, kim ne zaman başlattı"
                throw new BusinessException(SharedErrorCodes.BranchStockFrozen)
                    .WithData("OrganizationUnitId", organizationUnitId)
                    .WithData("FrozenReferenceId", state.FrozenReferenceId)
                    .WithData("FrozenAt", state.FrozenAt)
                    .WithData("FrozenByUserId", state.FrozenByUserId);
            }
        }

        public virtual async Task FreezeAsync(
            Guid organizationUnitId,
            BranchFreezeReason reason,
            Guid? referenceId,
            Guid frozenByUserId)
        {
            var state = await _repository.FindAsync(organizationUnitId);

            if (state == null)
            {
                state = new BranchOperationState(organizationUnitId);
                state.Freeze(reason, referenceId, frozenByUserId, Clock.Now);

                await _repository.InsertAsync(state, autoSave: true);
                return;
            }

            state.Freeze(reason, referenceId, frozenByUserId, Clock.Now);
            await _repository.UpdateAsync(state, autoSave: true);
        }

        /// <summary>
        /// Dondurmayı yalnızca onu koyan akış çözebilir - sebep/referans eşleşmezse
        /// <see cref="SharedErrorCodes.BranchFreezeOwnerMismatch"/> fırlatılır.
        /// </summary>
        public virtual async Task UnfreezeAsync(
            Guid organizationUnitId,
            BranchFreezeReason expectedReason,
            Guid? expectedReferenceId)
        {
            var state = await _repository.GetAsync(organizationUnitId);
            state.Unfreeze(expectedReason, expectedReferenceId);

            await _repository.UpdateAsync(state, autoSave: true);
        }

        /// <summary>
        /// "Hangi şubeler şu an donmuş" - tek sorgu. Şube filtresi uygulanmadığından kiracının TÜM
        /// donmuş şubelerini döner; sonucu doğrudan dışa verme, çağıranın erişebildiği şube kümesine
        /// kırp (bkz. StockVisibilityGuard).
        /// </summary>
        public virtual async Task<List<BranchOperationState>> GetFrozenBranchesAsync()
        {
            return await _repository.GetListAsync(x => x.IsStockFrozen);
        }
    }
}
