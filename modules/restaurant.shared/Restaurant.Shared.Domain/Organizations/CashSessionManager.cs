using Restaurant.Shared.Authority;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// Kasa oturumları (cash sessions) ve hareketleri (cash movements) ile ilgili iş mantığını kapsar. Bu sınıf, oturum açma, kapama, hareket ekleme ve toplamları hesaplama gibi işlemleri sağlar.
    /// </summary>
    public class CashSessionManager : DomainService, ICashSessionGuard
    {
        private readonly IRepository<CashSession, Guid> _cashSessionRepository;
        private readonly IRepository<CashMovement, Guid> _cashMovementRepository;
        private readonly BranchOwnedWriteGuard _writeGuard;

        public CashSessionManager(
            IRepository<CashSession, Guid> cashSessionRepository,
            IRepository<CashMovement, Guid> cashMovementRepository,
            BranchOwnedWriteGuard writeGuard)
        {
            _cashSessionRepository = cashSessionRepository;
            _cashMovementRepository = cashMovementRepository;
            _writeGuard = writeGuard;
        }

        public virtual Task<CashSession?> GetOpenSessionAsync(Guid cashierUserId)
        {
            return _cashSessionRepository.FirstOrDefaultAsync(
                s => s.CashierUserId == cashierUserId && s.Status == CashSessionStatus.Open);
        }

        public virtual async Task<Guid?> GetOpenSessionIdAsync(Guid cashierUserId)
        {
            var session = await GetOpenSessionAsync(cashierUserId);
            return session?.Id;
        }

        public virtual async Task EnsureCashSessionOpenAsync(Guid cashierUserId)
        {
            var session = await GetOpenSessionAsync(cashierUserId);

            if (session == null)
            {
                throw new BusinessException(SharedErrorCodes.CashSessionNotOpen)
                    .WithData("CashierUserId", cashierUserId);
            }
        }

        /// <summary> Verilen organizasyon birimi için açık kasa oturumlarını döndürür. </summary>
        public virtual Task<List<CashSession>> GetOpenSessionsForBranchAsync(Guid organizationUnitId)
        {
            return _cashSessionRepository.GetListAsync(
                s => s.OrganizationUnitId == organizationUnitId && s.Status == CashSessionStatus.Open);
        }

        public virtual async Task<CashSession> OpenSessionAsync(
            Guid organizationUnitId,
            Guid cashierUserId,
            decimal openingFloat,
            Guid openedByUserId,
            DateTime now)
        {
            var existingOpenSession = await GetOpenSessionAsync(cashierUserId);

            if (existingOpenSession != null)
            {
                throw new BusinessException(SharedErrorCodes.CashSessionAlreadyOpen)
                    .WithData("CashierUserId", cashierUserId)
                    .WithData("ExistingCashSessionId", existingOpenSession.Id);
            }

            var session = new CashSession(Sync.ReplayContext.Operation?.AggregateId ?? GuidGenerator.Create(), organizationUnitId, cashierUserId, openingFloat, now, openedByUserId);
            if (Sync.ReplayContext.Operation != null) session.CreationTime = now;

            // bkz. REST-295 - oturumu açan otorite sahibi olur; kutuda açılan kasa buluttan kapatılamaz.
            await _writeGuard.AcquireIfBranchAuthorityAsync(session, organizationUnitId, now);

            await _cashSessionRepository.InsertAsync(session, autoSave: true);
            return session;
        }

        public virtual async Task<CashSession> GetSessionAsync(Guid cashSessionId)
        {
            return await _cashSessionRepository.GetAsync(cashSessionId);
        }

        public virtual async Task<CashSession> CloseSessionAsync(
            Guid cashSessionId,
            decimal countedCash,
            decimal expectedCash,
            Guid closedByUserId,
            DateTime now)
        {
            var session = await _cashSessionRepository.GetAsync(cashSessionId);

            await _writeGuard.EnsureCanWriteAsync(session, session.Id, session.OrganizationUnitId);

            session.Close(countedCash, expectedCash, now, closedByUserId);
            await _cashSessionRepository.UpdateAsync(session, autoSave: true);
            return session;
        }

        public virtual async Task<CashSession> CloseSessionAsync(
            Guid cashSessionId,
            decimal countedCash,
            CashSessionClosingCalculation calculation,
            Guid closedByUserId,
            DateTime now)
        {
            var session = await _cashSessionRepository.GetAsync(cashSessionId);

            await _writeGuard.EnsureCanWriteAsync(session, session.Id, session.OrganizationUnitId);

            session.Close(countedCash, calculation, now, closedByUserId);
            await _cashSessionRepository.UpdateAsync(session, autoSave: true);
            return session;
        }

        /// <summary>
        /// bkz. REST-295 - kapanmış oturumun sahipliğini buluta geri bırakır. HTTP yüzeyine
        /// açılmaz: senkron uygulayıcısı, kapanış replay'iyle AYNI Unit of Work içinde çağırır.
        /// Ayrı bir işlemde çağrılsaydı, sahiplik bırakılmış ama kapanış henüz buluta ulaşmamış
        /// bir aralık doğar ve merkez eksik veriyle düzeltme yapabilirdi.
        /// </summary>
        public virtual async Task<CashSession> ReleaseOwnershipAfterSuccessfulSyncAsync(
            CashSession session,
            Guid ownerOrganizationUnitId,
            long expectedOwnershipVersion,
            DateTime releasedAt)
        {
            session.ReleaseOwnershipAfterSuccessfulSync(ownerOrganizationUnitId, expectedOwnershipVersion, releasedAt);
            return await _cashSessionRepository.UpdateAsync(session, autoSave: false);
        }

        public virtual async Task<CashMovement> AddMovementAsync(
            Guid cashSessionId,
            CashMovementType type,
            decimal amount,
            string description)
        {
            var session = await _cashSessionRepository.GetAsync(cashSessionId);

            // Hareket ayrı bir aggregate gibi görünse de kasa oturumunun bakiyesini değiştirir;
            // sahiplik kontrolü oturum üzerinden yapılır.
            await _writeGuard.EnsureCanWriteAsync(session, session.Id, session.OrganizationUnitId);

            if (session.Status != CashSessionStatus.Open)
            {
                throw new BusinessException(SharedErrorCodes.CashSessionAlreadyClosed)
                    .WithData("CashSessionId", cashSessionId);
            }

            var replay = Sync.ReplayContext.Operation;
            var movement = new CashMovement(replay?.SourceResult.GetProperty("id").GetGuid() ?? GuidGenerator.Create(), session.OrganizationUnitId, cashSessionId, type, amount, description);
            if (replay != null) movement.CreationTime = replay.OccurredAt;
            await _cashMovementRepository.InsertAsync(movement, autoSave: true);
            return movement;
        }

        /// <summary> Verilen kasa oturumu için nakit giriş ve çıkış toplamlarını döndürür. </summary>
        public virtual async Task<(decimal CashIn, decimal CashOut)> GetMovementTotalsAsync(Guid cashSessionId)
        {
            var movements = await _cashMovementRepository.GetListAsync(m => m.CashSessionId == cashSessionId);

            var cashIn = movements.Where(m => m.Type.IsCashIn()).Sum(m => m.Amount);
            var cashOut = movements.Where(m => !m.Type.IsCashIn()).Sum(m => m.Amount);

            return (cashIn, cashOut);
        }

        /// <summary>
        /// Verilen birden fazla kasa oturumu için nakit giriş ve çıkış toplamlarını döndürür. Sonuç, her bir kasa oturumu kimliği için nakit giriş ve çıkış toplamlarını içeren bir sözlük olarak döndürülür.
        /// </summary>
        public virtual async Task<Dictionary<Guid, (decimal CashIn, decimal CashOut)>> GetMovementTotalsBulkAsync(List<Guid> cashSessionIds)
        {
            var movements = await _cashMovementRepository.GetListAsync(m => cashSessionIds.Contains(m.CashSessionId));

            return movements
                .GroupBy(m => m.CashSessionId)
                .ToDictionary(
                    g => g.Key,
                    g => (
                        CashIn: g.Where(m => m.Type.IsCashIn()).Sum(m => m.Amount),
                        CashOut: g.Where(m => !m.Type.IsCashIn()).Sum(m => m.Amount)
                    ));
        }
    }
}
