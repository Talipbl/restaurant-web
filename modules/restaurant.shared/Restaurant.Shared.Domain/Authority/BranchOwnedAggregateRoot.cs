using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;

namespace Restaurant.Shared.Authority;

/// <summary>
/// bkz. REST-295 - şube sahipliği alabilen aggregate'lerin ortak tabanı.
///
/// Sahiplik alanları ve sürüm (fencing) mantığı entity başına kopyalanmaz: sipariş tarafındaki
/// karşılığı (<c>Restaurant.Order.Entities.Order</c>) kendi hata kodlarını kullandığı için ayrı
/// durur, ama Shared modülünün şube-yazarlı aggregate'leri aynı davranışı paylaşır. Kopyalanmış
/// bir sürüm mantığı, iki aggregate'in fencing kurallarının sessizce ayrışması demek olurdu.
///
/// <b>Manuel devir yoktur.</b> Sipariş merkezden düzeltilebilen bir belgedir ve bu yüzden açık
/// devir akışı vardır; vardiya ve iş günü şubede açılıp şubede kapanır. Merkezin bunları
/// devralması diye bir operasyonel akış tanımlı değil, dolayısıyla böyle bir yüzey de açılmaz —
/// açılsaydı, kutu ağdan kopukken merkezin şubenin kasasını devralması mümkün olur ve tek yazar
/// garantisi tam da en çok gerektiği anda bozulurdu.
/// </summary>
public abstract class BranchOwnedAggregateRoot<TKey> : FullAuditedAggregateRoot<TKey>, IBranchOwnedAggregate
{
    /// <summary>
    /// Aggregate'in tek yazarlı otoritesi. <c>null</c> bulut sahipliğini, bir değer ise ilgili
    /// OrganizationUnit şubesinin sahipliğini ifade eder.
    /// </summary>
    public Guid? OwnerOrganizationUnitId { get; private set; }

    public DateTime? OwnershipAcquiredAt { get; private set; }

    /// <summary>
    /// Her sahiplik değişiminde artan fencing değeri. Gecikmiş replay komutları bu sürümü
    /// taşıyarak eski sahibin yazılarının uygulanmasını engeller.
    /// </summary>
    public long OwnershipVersion { get; private set; }

    protected BranchOwnedAggregateRoot()
    {
    }

    protected BranchOwnedAggregateRoot(TKey id) : base(id)
    {
    }

    /// <summary>Bulut sahipliğindeki yeni aggregate'i bir şubeye verir.</summary>
    public void AcquireOwnership(Guid organizationUnitId, DateTime acquiredAt, long expectedVersion)
    {
        if (organizationUnitId == Guid.Empty)
        {
            throw new ArgumentException("Owner organization unit cannot be empty.", nameof(organizationUnitId));
        }

        if (OwnerOrganizationUnitId.HasValue)
        {
            throw new BusinessException(SharedErrorCodes.OwnershipTransferNotAllowed)
                .WithData("OwnerOrganizationUnitId", OwnerOrganizationUnitId)
                .WithData("TargetOrganizationUnitId", organizationUnitId);
        }

        ChangeOwnership(organizationUnitId, acquiredAt, expectedVersion);
    }

    /// <summary>
    /// Sahipliği buluta geri bırakır. Yalnızca aggregate kapandıktan SONRA çağrılabilir
    /// (<see cref="IsOwnershipReleasable"/>) ve bugün yalnızca senkron uygulayıcısı çağırır —
    /// açık bir vardiyanın sahipliğini bırakmak, kutu hâlâ ona yazarken buluta yazma izni
    /// vermek demek olurdu.
    /// </summary>
    internal void ReleaseOwnershipAfterSuccessfulSync(
        Guid ownerOrganizationUnitId,
        long expectedVersion,
        DateTime releasedAt)
    {
        if (!IsOwnershipReleasable)
        {
            throw new BusinessException(SharedErrorCodes.OwnershipReleaseRequiresClosedAggregate)
                .WithData("AggregateId", Id)
                .WithData("AggregateType", GetType().Name);
        }

        if (OwnerOrganizationUnitId != ownerOrganizationUnitId)
        {
            throw new BusinessException(SharedErrorCodes.WriteAuthorityMismatch)
                .WithData("AggregateId", Id)
                .WithData("OwnerOrganizationUnitId", OwnerOrganizationUnitId)
                .WithData("CurrentOrganizationUnitId", ownerOrganizationUnitId);
        }

        ChangeOwnership(null, releasedAt, expectedVersion);
    }

    /// <summary>Sahipliğin bırakılabileceği durum; her aggregate kendi kapanış tanımını verir.</summary>
    protected abstract bool IsOwnershipReleasable { get; }

    private void ChangeOwnership(Guid? targetOrganizationUnitId, DateTime changedAt, long expectedVersion)
    {
        if (expectedVersion != OwnershipVersion)
        {
            throw new BusinessException(SharedErrorCodes.OwnershipVersionMismatch)
                .WithData("AggregateId", Id)
                .WithData("ExpectedOwnershipVersion", expectedVersion)
                .WithData("ActualOwnershipVersion", OwnershipVersion);
        }

        OwnerOrganizationUnitId = targetOrganizationUnitId;
        OwnershipAcquiredAt = targetOrganizationUnitId.HasValue ? changedAt : null;
        OwnershipVersion++;
    }
}
