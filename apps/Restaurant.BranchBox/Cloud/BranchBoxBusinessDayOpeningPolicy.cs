using Microsoft.Extensions.Logging;
using Restaurant.Devices.Identity;
using Restaurant.Shared;
using Restaurant.Shared.Organizations;
using Volo.Abp;

namespace Restaurant.BranchBox.Cloud;

/// <summary>Revoke sonrasında yeni iş günü açılmasını engeller; açık günün kapanışına dokunmaz.</summary>
public sealed class BranchBoxBusinessDayOpeningPolicy : IBusinessDayOpeningPolicy
{
    private readonly IBranchBoxIdentityStore _identityStore;
    private readonly BranchBoxOptions _options;
    private readonly ILogger<BranchBoxBusinessDayOpeningPolicy> _logger;

    public BranchBoxBusinessDayOpeningPolicy(
        IBranchBoxIdentityStore identityStore,
        Microsoft.Extensions.Options.IOptions<BranchBoxOptions> options,
        ILogger<BranchBoxBusinessDayOpeningPolicy> logger)
    {
        _identityStore = identityStore;
        _options = options.Value;
        _logger = logger;
    }

    public async Task EnsureCanOpenAsync(Guid organizationUnitId)
    {
        if (organizationUnitId != _options.OrganizationUnitId)
        {
            return;
        }

        try
        {
            var identity = await _identityStore.ReadAsync();
            if (identity?.IsRevoked == true)
            {
                throw new BusinessException(SharedErrorCodes.BusinessDayBranchBoxRevoked)
                    .WithData("OrganizationUnitId", organizationUnitId)
                    .WithData("RevokedAt", identity.RevokedAt!.Value);
            }
        }
        catch (BranchBoxIdentityException exception)
        {
            // Kimlik dosyası arızası yerel satış akışını düşürmez; bulut ajanı ayrıca kalıcı
            // operatör müdahalesi durumuna geçer.
            _logger.LogError(
                "BranchBox kimliği okunamadığı için revoke durumu doğrulanamadı: {ExceptionType}",
                exception.GetType().Name);
        }
    }
}
