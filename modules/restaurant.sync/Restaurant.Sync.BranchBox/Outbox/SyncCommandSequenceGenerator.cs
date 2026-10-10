using System.Collections.Concurrent;
using System.Collections.Generic;
using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Sync.Entities;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Outbox;

public interface ISyncCommandSequenceGenerator
{
    Task<long> NextAsync(Guid? tenantId, Guid organizationUnitId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Şubenin komut ve olaylarının ortak sırası. BranchBox tek süreç çalışır. Sayaç ilk kullanımda
/// komut ve olay outbox'larındaki en büyük değerden başlar, sonra süreç içinde kilitli artırılır. Kilit UoW kapanana kadar tutulur: daha büyük sıra alan ikinci
/// transaction birinciden önce commit edip worker'a görünemez. Rollback sıra boşluğu bırakabilir;
/// boşluk teslim sırasını bozmaz.
/// </summary>
public class SyncCommandSequenceGenerator : ISyncCommandSequenceGenerator, ITransientDependency
{
    private static readonly ConcurrentDictionary<(Guid? TenantId, Guid OrganizationUnitId), State> States = new();
    private static readonly ConditionalWeakTable<IUnitOfWork, UnitOfWorkState> UnitOfWorkStates = new();
    private readonly IRepository<SyncCommand, Guid> _repository;
    private readonly IRepository<SyncEventOutbox, Guid> _eventRepository;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public SyncCommandSequenceGenerator(
        IRepository<SyncCommand, Guid> repository,
        IRepository<SyncEventOutbox, Guid> eventRepository,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _repository = repository;
        _eventRepository = eventRepository;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public async Task<long> NextAsync(
        Guid? tenantId,
        Guid organizationUnitId,
        CancellationToken cancellationToken = default)
    {
        var currentUnitOfWork = _unitOfWorkManager.Current ??
            throw new InvalidOperationException("Senkron komut sırası aktif Unit of Work olmadan üretilemez.");
        var key = (tenantId, organizationUnitId);
        var state = States.GetOrAdd(key, static _ => new State());
        var unitOfWorkState = UnitOfWorkStates.GetValue(currentUnitOfWork, static _ => new UnitOfWorkState());
        var ownsGate = unitOfWorkState.Owns(key);
        GateLease? lease = null;

        if (!ownsGate)
        {
            await state.Gate.WaitAsync(cancellationToken);
            unitOfWorkState.Add(key);
            lease = new GateLease(state.Gate, unitOfWorkState, key);

            // Aynı UoW içindeki başka bir işaretli çağrı kilidi yeniden almaz. UoW commit veya
            // rollback ile dispose olduğunda sıradaki transaction devam eder.
            currentUnitOfWork.Disposed += (_, _) => lease.Release();
        }

        try
        {
            if (!state.Initialized)
            {
                var commands = await _repository.GetQueryableAsync();
                var lastCommand = await commands
                    .Where(x => x.TenantId == tenantId && x.OrganizationUnitId == organizationUnitId)
                    .Select(x => (long?)x.Seq)
                    .MaxAsync(cancellationToken) ?? 0;
                var events = await _eventRepository.GetQueryableAsync();
                var lastEvent = await events
                    .Where(x => x.TenantId == tenantId && x.OrganizationUnitId == organizationUnitId)
                    .Select(x => (long?)x.BranchSeq)
                    .MaxAsync(cancellationToken) ?? 0;
                state.Value = Math.Max(lastCommand, lastEvent);
                state.Initialized = true;
            }

            state.Value = checked(state.Value + 1);
            return state.Value;
        }
        catch
        {
            lease?.Release();
            throw;
        }
    }

    private sealed class State
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public bool Initialized { get; set; }
        public long Value { get; set; }
    }

    private sealed class UnitOfWorkState
    {
        private readonly HashSet<(Guid? TenantId, Guid OrganizationUnitId)> _keys = new();

        public bool Owns((Guid? TenantId, Guid OrganizationUnitId) key)
        {
            lock (_keys)
            {
                return _keys.Contains(key);
            }
        }

        public void Add((Guid? TenantId, Guid OrganizationUnitId) key)
        {
            lock (_keys)
            {
                _keys.Add(key);
            }
        }

        public bool Remove((Guid? TenantId, Guid OrganizationUnitId) key)
        {
            lock (_keys)
            {
                return _keys.Remove(key);
            }
        }
    }

    private sealed class GateLease
    {
        private readonly SemaphoreSlim _gate;
        private readonly UnitOfWorkState _unitOfWorkState;
        private readonly (Guid? TenantId, Guid OrganizationUnitId) _key;
        private int _released;

        public GateLease(
            SemaphoreSlim gate,
            UnitOfWorkState unitOfWorkState,
            (Guid? TenantId, Guid OrganizationUnitId) key)
        {
            _gate = gate;
            _unitOfWorkState = unitOfWorkState;
            _key = key;
        }

        public void Release()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0)
            {
                return;
            }

            _unitOfWorkState.Remove(_key);
            _gate.Release();
        }
    }
}
