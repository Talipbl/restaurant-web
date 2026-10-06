using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Restaurant.Sync.Dtos;

/// <summary>Servis/tip adı çalıştırılmaz; komut adı sunucudaki kapalı kayıt listesinden çözülür.</summary>
/// <param name="Attachments">
/// Kutunun komut çalışırken eklediği, sonuçta olmayan veriler (bkz. <c>ReplayContext.Attach</c>,
/// spec 0003 CB-6). İsteğe bağlıdır: yoksa yazılmaz, böylece eklentisiz komutun yükü eskisiyle
/// aynı kalır; eski bulut bilmediği alanı yok sayar, eski kutunun komutunda alan yoktur.
/// </param>
public sealed record SyncInvocationPayload(
    IReadOnlyDictionary<string, JsonElement> Arguments,
    JsonElement SourceResult,
    long PreviousCommittedSeq,
    long ExpectedOwnershipVersion,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyDictionary<string, JsonElement>? Attachments = null);
