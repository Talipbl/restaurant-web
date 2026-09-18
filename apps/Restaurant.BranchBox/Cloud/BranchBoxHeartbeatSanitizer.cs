using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Dtos;

namespace Restaurant.BranchBox.Cloud;

/// <summary>
/// bkz. REST-330 - kanal hata metninin buluta çıkmadan önceki SON durağı.
///
/// <para>
/// Hata metinleri istisna mesajlarından gelir ve içerikleri kutunun kontrolünde değildir:
/// HTTP hatası bir URL'yi, EF hatası bir satır değerini, TLS hatası sertifika ayrıntısını
/// taşıyabilir. Buluta yalnız kısa ve maskelenmiş bir özet + <b>korelasyon kimliği</b> gider;
/// ayrıntı kutunun kendi günlüğünde aynı kimlikle bulunur.
/// </para>
/// </summary>
public static partial class BranchBoxHeartbeatSanitizer
{
    public const string Redacted = "[REDACTED]";

    /// <summary>
    /// Metni maskeler ve kısaltır. Maskelenen: kimlik sırrı (birebir), PEM blokları (özel anahtar
    /// dâhil), <c>pin/password/secret/token/credential</c> anahtarlı değerler ve 24 karakterden
    /// uzun token benzeri diziler (base64/hex sırlar, hash'ler).
    /// </summary>
    public static string? Sanitize(string? value, string? credential)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var sanitized = value;
        if (!string.IsNullOrEmpty(credential))
        {
            sanitized = sanitized.Replace(credential, Redacted, StringComparison.Ordinal);
        }

        sanitized = PemBlock().Replace(sanitized, Redacted);
        sanitized = SecretAssignment().Replace(sanitized, match => match.Groups["key"].Value + "=" + Redacted);
        sanitized = LongToken().Replace(sanitized, Redacted);
        sanitized = Whitespace().Replace(sanitized, " ").Trim();

        return Truncate(sanitized, BranchBoxChannelHealthConsts.MaxErrorSummaryLength);
    }

    /// <summary>
    /// Ham metinden türetilen kısa, deterministik kimlik: aynı hata her heartbeat'te aynı
    /// kimliği alır, yani bulutta tekrar eden hata "yeni hata" gibi görünmez.
    /// </summary>
    public static string? CreateCorrelationId(BranchBoxChannel channel, string? rawError)
    {
        if (string.IsNullOrWhiteSpace(rawError))
        {
            return null;
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(channel + "\n" + rawError));
        return "bbx-" + Convert.ToHexString(hash, 0, 8).ToLowerInvariant();
    }

    public static string Truncate(string value, int maximumLength) =>
        value.Length <= maximumLength ? value : value[..maximumLength];

    [GeneratedRegex(@"-----BEGIN [A-Z0-9 ]+-----[\s\S]*?(-----END [A-Z0-9 ]+-----|$)")]
    private static partial Regex PemBlock();

    // Anahtar tırnaklı olabilir (JSON gövdesi: "password":"x"); değer tırnak/ayraçta biter.
    [GeneratedRegex(@"(?<key>\b(pin|pincode|pinhash|password|parola|secret|token|credential|apikey|api_key)\b)[""']?\s*[:=]\s*[""']?[^\s""',;}]+",
        RegexOptions.IgnoreCase)]
    private static partial Regex SecretAssignment();

    [GeneratedRegex(@"[A-Za-z0-9+/=_\-]{24,}")]
    private static partial Regex LongToken();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}

/// <summary>
/// bkz. REST-330 - heartbeat gövdesini <see cref="BranchBoxChannelHealthConsts.MaxHeartbeatPayloadBytes"/>
/// sınırına sığdırır. Bulut sınırı aşan gövdeyi reddeder; reddedilen heartbeat kutuyu
/// bulutun gözünde çevrimdışı yapacağı için sınıra kutu tarafında uyulur ve önce en az
/// değerli bilgi (serbest metin özetler) atılır — kodlar ve sayaçlar korunur.
/// </summary>
public static class BranchBoxHeartbeatPayloadGuard
{
    public static int Measure(BranchBoxHeartbeatDto dto) =>
        JsonSerializer.SerializeToUtf8Bytes(dto, JsonSerializerOptions.Web).Length;

    public static BranchBoxHeartbeatDto Fit(BranchBoxHeartbeatDto dto)
    {
        if (Measure(dto) <= BranchBoxChannelHealthConsts.MaxHeartbeatPayloadBytes)
        {
            return dto;
        }

        foreach (var channel in dto.Channels ?? [])
        {
            channel.ErrorSummary = null;
        }

        if (Measure(dto) <= BranchBoxChannelHealthConsts.MaxHeartbeatPayloadBytes)
        {
            return dto;
        }

        dto.LastErrorSummary = null;
        return dto;
    }
}
