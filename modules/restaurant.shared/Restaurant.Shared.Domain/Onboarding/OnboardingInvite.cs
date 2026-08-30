using System;

namespace Restaurant.Shared.Onboarding;

/// <summary>
/// bkz. REST-268 - yeni üretilmiş bir davetin HAM token'ı ve son geçerlilik anı.
///
/// Ham token yalnızca burada, bir kez var olur; veritabanında hash'i tutulduğu için bir daha
/// okunamaz. Bu tip loglanmamalı, önbelleğe alınmamalı - doğrudan link kurmakta kullanılıp
/// bırakılmalıdır.
/// </summary>
/// <param name="RawToken">Yalnızca linki kurmak için. Asla saklanmaz/loglanmaz.</param>
/// <param name="ExpiresAt">Son geçerlilik anı (Clock.Now ile aynı zaman kaynağında).</param>
public sealed record OnboardingInvite(string RawToken, DateTime ExpiresAt);
