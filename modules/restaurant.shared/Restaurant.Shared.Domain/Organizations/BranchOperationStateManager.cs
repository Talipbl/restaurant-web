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

        public virtual async Task EnsureBranchWritesAllowedAsync(Guid organizationUnitId)
        {
            var state = await _repository.FindAsync(organizationUnitId);

            EnsureNotCutoverLocked(state);
        }

        public virtual async Task EnsureStockOperationsAllowedAsync(Guid organizationUnitId)
        {
            var state = await _repository.FindAsync(organizationUnitId);

            // Cutover ŞUBEYE AİT HER yazmayı kapatır; stok işlemi de buna dâhildir. Kontrolü
            // stok dondurmadan önce yapıyoruz ki "neden yazamıyorum" sorusunun cevabı en kapsayıcı
            // sebebi göstersin.
            EnsureNotCutoverLocked(state);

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

        /* ========================================
         * KUTU GEÇİŞ KİLİDİ (bkz. REST-319)
         * ======================================== */

        /// <summary>
        /// Geçiş kilidini koyar; satır yoksa oluşturur. Aynı kutu için idempotenttir — paket
        /// üretimi yeniden denenebilir bir işlemdir.
        /// </summary>
        public virtual async Task LockForCutoverAsync(
            Guid organizationUnitId,
            Guid branchBoxId,
            Guid lockedByUserId)
        {
            var state = await _repository.FindAsync(organizationUnitId);

            if (state == null)
            {
                state = new BranchOperationState(organizationUnitId);
                state.LockForCutover(branchBoxId, lockedByUserId, Clock.Now);

                await _repository.InsertAsync(state, autoSave: true);
                return;
            }

            state.LockForCutover(branchBoxId, lockedByUserId, Clock.Now);
            await _repository.UpdateAsync(state, autoSave: true);
        }

        /// <summary>Geçiş kilidini kaldırır; kilidi koyan kutu dışında kimse çözemez.</summary>
        public virtual async Task ReleaseCutoverLockAsync(Guid organizationUnitId, Guid branchBoxId)
        {
            var state = await _repository.FindAsync(organizationUnitId);

            if (state == null)
            {
                return;
            }

            state.ReleaseCutoverLock(branchBoxId);
            await _repository.UpdateAsync(state, autoSave: true);
        }

        public virtual async Task<bool> IsCutoverLockedAsync(Guid organizationUnitId)
        {
            var state = await _repository.FindAsync(organizationUnitId);
            return state?.IsCutoverLocked ?? false;
        }

        private static void EnsureNotCutoverLocked(BranchOperationState? state)
        {
            if (state is not { IsCutoverLocked: true })
            {
                return;
            }

            throw new BusinessException(SharedErrorCodes.BranchCutoverLocked)
                .WithData("OrganizationUnitId", state.OrganizationUnitId)
                .WithData("CutoverBranchBoxId", state.CutoverBranchBoxId)
                .WithData("CutoverLockedAt", state.CutoverLockedAt);
        }
    }
}
