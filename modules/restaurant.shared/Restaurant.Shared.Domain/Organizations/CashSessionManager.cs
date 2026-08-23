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
    /// bkz. REST-216 - CashSession/CashMovement'ın tek yazma/okuma yolu (BusinessDayManager -
    /// REST-215 - ile AYNI desen). Beklenen nakit hesabı (açılış florası + nakit satış + nakit
    /// girişleri - nakit çıkışları) cross-module bir girdi (Order'daki nakit satış toplamı)
    /// gerektirdiğinden BURADA DEĞİL, CashSessionAppService.CloseAsync'te hesaplanıp
    /// CloseSessionAsync'e hazır değer olarak geçirilir.
    /// </summary>
    public class CashSessionManager : DomainService, ICashSessionGuard
    {
        private readonly IRepository<CashSession, Guid> _cashSessionRepository;
        private readonly IRepository<CashMovement, Guid> _cashMovementRepository;

        public CashSessionManager(
            IRepository<CashSession, Guid> cashSessionRepository,
            IRepository<CashMovement, Guid> cashMovementRepository)
        {
            _cashSessionRepository = cashSessionRepository;
            _cashMovementRepository = cashMovementRepository;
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

        /// <summary>bkz. REST-215/216 bağımlılığı - gün sonu alınmadan önce şubede açık oturum kalmadığı doğrulanır.</summary>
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

            var session = new CashSession(GuidGenerator.Create(), organizationUnitId, cashierUserId, openingFloat, now, openedByUserId);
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

            session.Close(countedCash, expectedCash, now, closedByUserId);
            await _cashSessionRepository.UpdateAsync(session, autoSave: true);
            return session;
        }

        /// <summary>CreatorId ABP audit tarafından otomatik doldurulur (bkz. CashMovement : CreationAuditedAggregateRoot).</summary>
        public virtual async Task<CashMovement> AddMovementAsync(
            Guid cashSessionId,
            CashMovementType type,
            decimal amount,
            string description)
        {
            var session = await _cashSessionRepository.GetAsync(cashSessionId);

            if (session.Status != CashSessionStatus.Open)
            {
                throw new BusinessException(SharedErrorCodes.CashSessionAlreadyClosed)
                    .WithData("CashSessionId", cashSessionId);
            }

            var movement = new CashMovement(GuidGenerator.Create(), session.OrganizationUnitId, cashSessionId, type, amount, description);
            await _cashMovementRepository.InsertAsync(movement, autoSave: true);
            return movement;
        }

        /// <summary>bkz. REST-216 beklenen nakit formülü - kasa oturumundaki tüm hareketlerin (giriş - çıkış) toplamı.</summary>
        public virtual async Task<(decimal CashIn, decimal CashOut)> GetMovementTotalsAsync(Guid cashSessionId)
        {
            var movements = await _cashMovementRepository.GetListAsync(m => m.CashSessionId == cashSessionId);

            var cashIn = movements.Where(m => m.Type.IsCashIn()).Sum(m => m.Amount);
            var cashOut = movements.Where(m => !m.Type.IsCashIn()).Sum(m => m.Amount);

            return (cashIn, cashOut);
        }

        /// <summary>
        /// bkz. REST-220 - GetMovementTotalsAsync'in çoklu-oturum sürümü (kasa raporu N oturumu tek
        /// seferde listelediğinden, oturum başına ayrı sorgu yerine). Hiç hareketi olmayan bir
        /// cashSessionId için sözlükte satır YOKTUR - çağıran taraf (0, 0) olarak yorumlamalı.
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
