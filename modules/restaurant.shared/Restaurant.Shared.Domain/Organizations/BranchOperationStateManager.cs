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
    /// bkz. REST-207 - BranchOperationState'in tek yazma/okuma yolu. Dondurma/çözme yalnızca sayım
    /// akışından (REST-208) çağrılmalıdır; bu sınıf bilinçli olarak bir AppService/Controller'a
    /// bağlanmaz - genel bir "şubeyi dondur" ucu YOKTUR.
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
                // bkz. REST-209 - "net hata kodu: hangi şube, hangi sayım, kim ne zaman başlattı"
                // kabul kriteri için Frozen* alanları exception'a eklenir.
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

        public virtual async Task UnfreezeAsync(Guid organizationUnitId)
        {
            var state = await _repository.GetAsync(organizationUnitId);
            state.Unfreeze();

            await _repository.UpdateAsync(state, autoSave: true);
        }

        /// <summary>"Hangi şubeler şu an donmuş, ne kadar süredir" - tek sorgu (bkz. REST-207 kabul kriteri).</summary>
        public virtual async Task<List<BranchOperationState>> GetFrozenBranchesAsync()
        {
            return await _repository.GetListAsync(x => x.IsStockFrozen);
        }
    }
}
