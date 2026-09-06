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
        var description = _descriptor.Describe(invocation, attribute);
        var seq = await _sequenceGenerator.NextAsync(
            _currentTenant.Id,
            organizationUnitId,
            cancellationToken);
        var occurredAt = _clock.Now;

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

        // autoSave bilinçli olarak false: domain değişikliği ve outbox outer ABP UoW'nin aynı
        // commit'inde kalır. Burada ayrı UoW açmak atomiklik garantisini yok ederdi.
        await _repository.InsertAsync(command, autoSave: false, cancellationToken);
    }
}
