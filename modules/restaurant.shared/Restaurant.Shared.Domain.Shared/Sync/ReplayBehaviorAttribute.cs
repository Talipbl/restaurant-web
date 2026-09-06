using System;

namespace Restaurant.Shared.Sync;

public enum ReplayBehavior
{
    Preserve,
    SuppressExternalEffect
}

/// <summary>Olay tüketicisinin replay davranışı açıkça sınıflandırılmalıdır.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ReplayBehaviorAttribute(ReplayBehavior behavior) : Attribute
{
    public ReplayBehavior Behavior { get; } = behavior;
}
