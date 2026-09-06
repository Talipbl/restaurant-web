using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities.Events;
using Volo.Abp.EventBus;
using Volo.Abp.TenantManagement;
using Volo.Abp.Uow;

namespace Restaurant.Web.MultiTenancy;

/// <summary>
/// Tenant oluşturulduğunda ilk giriş davetini üretmek için bir olay işleyici.
/// </summary>
[Restaurant.Shared.Sync.ReplayBehaviorAttribute(Restaurant.Shared.Sync.ReplayBehavior.SuppressExternalEffect)]
public class TenantCreatedInviteHandler : ILocalEventHandler<EntityCreatedEventData<Tenant>>, ITransientDependency
{
    private readonly TenantInviteSender _tenantInviteSender;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly ILogger<TenantCreatedInviteHandler> _logger;

    public TenantCreatedInviteHandler(
        TenantInviteSender tenantInviteSender,
        IUnitOfWorkManager unitOfWorkManager,
        ILogger<TenantCreatedInviteHandler> logger)
    {
        _tenantInviteSender = tenantInviteSender;
        _unitOfWorkManager = unitOfWorkManager;
        _logger = logger;
    }

    public Task HandleEventAsync(EntityCreatedEventData<Tenant> eventData)
    {
        var tenantId = eventData.Entity.Id;
        var currentUow = _unitOfWorkManager.Current;

        if (currentUow == null)
        {
            // Aktif bir UoW yoksa doğrudan denenir.
            return IssueAsync(tenantId);
        }

        currentUow.OnCompleted(() => IssueAsync(tenantId));
        return Task.CompletedTask;
    }

    private async Task IssueAsync(Guid tenantId)
    {
        try
        {
            using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

            var result = await _tenantInviteSender.IssueAsync(tenantId, sendEmail: true);

            await uow.CompleteAsync();

            if (!result.EmailSent)
            {
                _logger.LogWarning(
                    "Kiracı {TenantId} için davet üretildi ancak e-posta gönderilemedi. Host admin panelinden yeniden gönderilebilir.",
                    tenantId);
            }
        }
        catch (Exception exception)
        {
            // Kiracı zaten oluşturuldu; buradaki bir hata onu geri alamaz ve almamalı da.
            // Host admin daveti panelden yeniden üretebilir.
            _logger.LogError(
                exception,
                "Kiracı {TenantId} için ilk giriş daveti üretilemedi.",
                tenantId);
        }
    }
}
