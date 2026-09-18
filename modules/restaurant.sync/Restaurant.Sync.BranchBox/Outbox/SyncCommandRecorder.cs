using Restaurant.Shared.Data;
using Restaurant.Shared.Sync;
using Restaurant.Sync.Entities;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.DynamicProxy;
using Volo.Abp.Guids;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;
using Volo.Abp.Users;
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using Microsoft.EntityFrameworkCore;

namespace Restaurant.Sync.Outbox;

public interface ISyncCommandRecorder
{
    Task RecordAsync(
        IAbpMethodInvocation invocation,
        SyncCommandAttribute attribute,
        CancellationToken cancellationToken = default);
}

public class SyncCommandRecorder : ISyncCommandRecorder, ITransientDependency
{
    private readonly ISyncCommandDescriptor _descriptor;
    private readonly ISyncCommandSequenceGenerator _sequenceGenerator;
    private readonly IRepository<SyncCommand, Guid> _repository;
    private readonly ICurrentTenant _currentTenant;
    private readonly ICurrentOrganizationUnit _currentOrganizationUnit;
    private readonly ICurrentTerminal _currentTerminal;
    private readonly ICurrentUser _currentUser;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IGuidGenerator _guidGenerator;
    private readonly IClock _clock;

    public SyncCommandRecorder(
        ISyncCommandDescriptor descriptor,
        ISyncCommandSequenceGenerator sequenceGenerator,
        IRepository<SyncCommand, Guid> repository,
        ICurrentTenant currentTenant,
        ICurrentOrganizationUnit currentOrganizationUnit,
        ICurrentTerminal currentTerminal,
        ICurrentUser currentUser,
        IUnitOfWorkManager unitOfWorkManager,
        IGuidGenerator guidGenerator,
        IClock clock)
    {
        _descriptor = descriptor;
        _sequenceGenerator = sequenceGenerator;
        _repository = repository;
        _currentTenant = currentTenant;
        _currentOrganizationUnit = currentOrganizationUnit;
        _currentTerminal = currentTerminal;
        _currentUser = currentUser;
        _unitOfWorkManager = unitOfWorkManager;
        _guidGenerator = guidGenerator;
        _clock = clock;
    }

    public async Task RecordAsync(
        IAbpMethodInvocation invocation,
        SyncCommandAttribute attribute,
        CancellationToken cancellationToken = default)
    {
        if (_unitOfWorkManager.Current == null || !_currentOrganizationUnit.Id.HasValue)
        {
            throw new BusinessException(SyncErrorCodes.CommandContextMissing)
                .WithData("Method", invocation.Method.Name);
        }

        var organizationUnitId = _currentOrganizationUnit.Id.Value;
        var seq = await _sequenceGenerator.NextAsync(
            _currentTenant.Id,
            organizationUnitId,
            cancellationToken);
        // Kilit UoW sonuna kadar tutulur. Rollback boşlukları yerine son gerçek komut bağlanır.
        var key = $"SyncPrevious:{_currentTenant.Id}:{organizationUnitId}";
        var uow = _unitOfWorkManager.Current!;
        var previous = uow.Items.TryGetValue(key, out var value) ? (long)value :
            await (await _repository.GetQueryableAsync())
                .Where(x => x.TenantId == _currentTenant.Id && x.OrganizationUnitId == organizationUnitId)
                .MaxAsync(x => (long?)x.Seq, cancellationToken) ?? 0;
        var description = _descriptor.Describe(invocation, attribute, previous);
        uow.Items[key] = seq;
        var occurredAt = BranchCommandExecutionContext.Current?.OccurredAt ?? ReplayContext.GetOperationTime(_clock);

        var command = new SyncCommand(
            _guidGenerator.Create(),
            organizationUnitId,
            seq,
            attribute.AggregateType,
            description.AggregateId,
            attribute.CommandName,
            attribute.PayloadVersion,
            description.PayloadJson,
            occurredAt,
            description.CatalogVersion,
            _currentUser.Id,
            _currentTerminal.Id)
        {
            TenantId = _currentTenant.Id
        };

        if (BranchCommandExecutionContext.Current is { } branchCommand)
        {
            command.SetCausation(branchCommand.CommandId);
        }

        // autoSave bilinçli olarak false: domain değişikliği ve outbox outer ABP UoW'nin aynı
        // commit'inde kalır. Burada ayrı UoW açmak atomiklik garantisini yok ederdi.
        await _repository.InsertAsync(command, autoSave: false, cancellationToken);
    }
}
