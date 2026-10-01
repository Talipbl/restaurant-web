using Restaurant.Shared.Organizations;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Shared.Authority;

/// <summary>
/// bkz. REST-295 - Shared modülünün şube-yazarlı aggregate'lerinde tek-yazar ve fencing kontrolü.
///
/// Sipariş tarafındaki <c>OrderWriteAuthorityGuard</c>'ın karşılığıdır; ayrı durmasının sebebi
/// hata kodlarının modül kaynaklarından gelmesidir (mesajlar Order/Shared kaynaklarında ayrı
/// lokalize edilir). Kontrol mantığı ikisinde de aynıdır ve aynı kalmalıdır.
///
/// Guard AppService'te değil, domain manager'larında çağrılır: vardiya ve iş günü mutasyonları
/// yalnızca <c>CashSessionManager</c>/<c>BusinessDayManager</c> üzerinden geçer ve bu servisler
/// iki host tarafından da paylaşılır. AppService'e konsaydı, kutunun içinden manager'ı doğrudan
/// çağıran bir akış (ör. senkron replay) guard'ı sessizce atlardı.
/// </summary>
public class BranchOwnedWriteGuard : ITransientDependency
{
    private readonly IWriteAuthorityContext _writeAuthorityContext;
    private readonly IBranchOperationGuard _branchOperationGuard;

    public BranchOwnedWriteGuard(
        IWriteAuthorityContext writeAuthorityContext,
        IBranchOperationGuard branchOperationGuard)
    {
        _writeAuthorityContext = writeAuthorityContext;
        _branchOperationGuard = branchOperationGuard;
    }

    /// <summary>
    /// bkz. REST-319 - yazma kontrolünün TAM hâli: önce şube geçiş kilidi, sonra sahiplik ve
    /// fencing. Mutasyonlar bunu çağırmalıdır.
    ///
    /// <para>
    /// <see cref="EnsureCanWrite"/> yalnız sahiplik/fencing bakar ve cutover kilidini
    /// <b>görmez</b>; ayrı durmasının tek sebebi sahiplik davranışının senkron olarak test
    /// edilebilmesidir. Yeni bir mutasyon yazarken bu async sürümü çağır.
    /// </para>
    /// </summary>
    public virtual async Task EnsureCanWriteAsync(
        IBranchOwnedAggregate aggregate,
        object aggregateId,
        Guid organizationUnitId)
    {
        await _branchOperationGuard.EnsureBranchWritesAllowedAsync(organizationUnitId);

        EnsureCanWrite(aggregate, aggregateId);
    }

    /// <summary>
    /// Sahiplik ve fencing kontrolü. <b>Cutover kilidini kontrol ETMEZ</b> — mutasyonlar
    /// <see cref="EnsureCanWriteAsync"/> çağırmalıdır.
    /// </summary>
    public virtual void EnsureCanWrite(IBranchOwnedAggregate aggregate, object aggregateId)
    {
        ArgumentNullException.ThrowIfNull(aggregate);

        if (AggregateAuthorityPolicy.GetDefaultAuthority(aggregate.GetType()) != WriteAuthorityKind.Branch)
        {
            throw new InvalidOperationException($"{aggregate.GetType().Name} is not registered as branch-owned.");
        }

        var authority = _writeAuthorityContext.Current;

        if (authority.ExpectedOwnershipVersion.HasValue &&
            authority.ExpectedOwnershipVersion.Value != aggregate.OwnershipVersion)
        {
            throw new BusinessException(SharedErrorCodes.OwnershipVersionMismatch)
                .WithData("AggregateId", aggregateId)
                .WithData("ExpectedOwnershipVersion", authority.ExpectedOwnershipVersion.Value)
                .WithData("ActualOwnershipVersion", aggregate.OwnershipVersion);
        }

        var isAllowed = aggregate.OwnerOrganizationUnitId switch
        {
            null => authority.Kind == WriteAuthorityKind.Cloud,
            var owner => authority.Kind == WriteAuthorityKind.Branch &&
                         authority.OrganizationUnitId == owner
        };

        if (isAllowed)
        {
            return;
        }

        throw new BusinessException(SharedErrorCodes.WriteAuthorityMismatch)
            .WithData("AggregateId", aggregateId)
            .WithData("AggregateType", aggregate.GetType().Name)
            .WithData("OwnerOrganizationUnitId", aggregate.OwnerOrganizationUnitId)
            .WithData("OwnershipVersion", aggregate.OwnershipVersion)
            .WithData("CurrentAuthority", authority.Kind.ToString())
            .WithData("CurrentOrganizationUnitId", authority.OrganizationUnitId);
    }

    /// <summary>
    /// Yeni bir aggregate şube adına açılıyorsa sahipliği alır; bulut adına açılıyorsa
    /// dokunmaz (sahipsiz = bulut). Şube, BAŞKA bir şubenin adına aggregate açamaz.
    ///
    /// <para>
    /// bkz. REST-319 - yeni aggregate AÇMAK da bir yazmadır: geçiş kilidi buradan da sorulur,
    /// yoksa cutover sırasında yeni bir iş günü veya kasa oturumu açılabilir ve paketin
    /// kapsamadığı bir kayıt doğardı.
    /// </para>
    /// </summary>
    public virtual async Task AcquireIfBranchAuthorityAsync<TKey>(
        BranchOwnedAggregateRoot<TKey> aggregate,
        Guid organizationUnitId,
        DateTime now)
    {
        await _branchOperationGuard.EnsureBranchWritesAllowedAsync(organizationUnitId);

        AcquireIfBranchAuthority(aggregate, organizationUnitId, now);
    }

    /// <summary>
    /// Sahiplik atamasının senkron çekirdeği; geçiş kilidini kontrol ETMEZ.
    /// Çağıranlar <see cref="AcquireIfBranchAuthorityAsync{TKey}"/> kullanmalıdır.
    /// </summary>
    public virtual void AcquireIfBranchAuthority<TKey>(
        BranchOwnedAggregateRoot<TKey> aggregate,
        Guid organizationUnitId,
        DateTime now)
    {
        ArgumentNullException.ThrowIfNull(aggregate);

        var authority = _writeAuthorityContext.Current;

        if (authority.Kind != WriteAuthorityKind.Branch)
        {
            return;
        }

        if (authority.OrganizationUnitId != organizationUnitId)
        {
            throw new BusinessException(SharedErrorCodes.WriteAuthorityMismatch)
                .WithData("AggregateType", aggregate.GetType().Name)
                .WithData("OrganizationUnitId", organizationUnitId)
                .WithData("CurrentOrganizationUnitId", authority.OrganizationUnitId);
        }

        aggregate.AcquireOwnership(organizationUnitId, now, expectedVersion: 0);
    }
}
