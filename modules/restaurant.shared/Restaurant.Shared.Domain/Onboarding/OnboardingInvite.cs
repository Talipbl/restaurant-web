using System;

namespace Restaurant.Shared.Onboarding;

/// <summary>
/// Onboarding davetini temsil eder. Bu, bir kullanıcının bir organizasyona katılmak için kullanabileceği tek seferlik bir davet bağlantısıdır.
/// </summary>
/// <param name="RawToken">Yalnızca linki kurmak için. Asla saklanmaz/loglanmaz.</param>
/// <param name="ExpiresAt">Son geçerlilik anı (Clock.Now ile aynı zaman kaynağında).</param>
public sealed record OnboardingInvite(string RawToken, DateTime ExpiresAt);
