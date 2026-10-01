using System.Collections.Generic;
using System.Text.Json;

namespace Restaurant.Sync.Dtos;

/// <summary>Servis/tip adı çalıştırılmaz; komut adı sunucudaki kapalı kayıt listesinden çözülür.</summary>
public sealed record SyncInvocationPayload(
    IReadOnlyDictionary<string, JsonElement> Arguments,
    JsonElement SourceResult,
    long PreviousCommittedSeq,
    long ExpectedOwnershipVersion);
