using System;

namespace Restaurant.Shared.Authority;

/// <summary>Aggregate otorite matrisinin tek kaynağı: varsayılan bulut, açık marker şube-yazarlı.</summary>
public static class AggregateAuthorityPolicy
{
    public static WriteAuthorityKind GetDefaultAuthority(Type aggregateType)
    {
        ArgumentNullException.ThrowIfNull(aggregateType);

        return typeof(IBranchOwnedAggregate).IsAssignableFrom(aggregateType)
            ? WriteAuthorityKind.Branch
            : WriteAuthorityKind.Cloud;
    }
}
