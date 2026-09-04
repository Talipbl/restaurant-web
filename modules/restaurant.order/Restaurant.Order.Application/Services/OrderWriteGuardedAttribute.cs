using System;

namespace Restaurant.Order.Services;

/// <summary>
/// Bir Order mutasyonunun <see cref="OrderWriteAuthorityGuard"/> üzerinden geçtiğini belirten
/// mimari sözleşme. Regresyon testi yeni mutasyonların bu sözleşmeyi atlamasını engeller.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class OrderWriteGuardedAttribute : Attribute;
