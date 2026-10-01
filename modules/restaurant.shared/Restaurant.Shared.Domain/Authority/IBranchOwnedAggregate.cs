using System;

namespace Restaurant.Shared.Authority;

/// <summary>
/// Varsayılan bulut otoritesinden açıkça ayrılıp şube sahipliği alabilen aggregate sözleşmesi.
/// Bu arayüzü uygulamayan bütün aggregate'ler fail-closed biçimde yalnızca bulut-yazarlıdır.
/// </summary>
public interface IBranchOwnedAggregate
{
    Guid? OwnerOrganizationUnitId { get; }

    DateTime? OwnershipAcquiredAt { get; }

    long OwnershipVersion { get; }
}
