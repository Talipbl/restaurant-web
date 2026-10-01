using Restaurant.Sync.Definition;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Json;
using Volo.Abp.Auditing;

namespace Restaurant.Sync.Dtos;

/// <summary>REST-327 tanım snapshot'ının tek bir parçasını isteyen kutu çağrısı.</summary>
public class DefinitionSyncRequestDto
{
    [Required]
    public Guid BoxId { get; set; }

    [Required]
    [DisableAuditing]
    public string Credential { get; set; } = string.Empty;

    public int ProtocolVersion { get; set; } = DefinitionSyncConsts.ProtocolVersion;

    /// <summary>Kutunun başarıyla uyguladığı son tam snapshot özeti.</summary>
    public string? KnownHash { get; set; }

    /// <summary>İlk parçadan sonra aynı snapshot'ın devamını istediğini kanıtlayan özet.</summary>
    public string? ExpectedHash { get; set; }

    [Range(0, int.MaxValue)]
    public int BatchIndex { get; set; }
}

/// <summary>
/// Tam snapshot'ın en fazla 512 KiB'lık bir taşıma parçası. Bütün parçalar alınmadan canlı
/// tablolara hiçbir şey uygulanmaz.
/// </summary>
public class DefinitionSyncBatchDto
{
    public bool Accepted { get; set; }
    public bool IsRevoked { get; set; }
    public bool IsEnabled { get; set; }
    public int ProtocolVersion { get; set; } = DefinitionSyncConsts.ProtocolVersion;
    public DateTime ServerTime { get; set; }
    public DateTime Version { get; set; }
    public string Hash { get; set; } = string.Empty;
    public bool IsUnchanged { get; set; }

    /// <summary>Parçalar alınırken kaynak değişti; istemci sıfırıncı parçadan başlamalı.</summary>
    public bool ResetRequired { get; set; }

    public int BatchIndex { get; set; }
    public int BatchCount { get; set; }
    public byte[] Content { get; set; } = Array.Empty<byte>();
}

/// <summary>Bootstrap'ın denenmiş EF-satır biçimini iki sürekli tanım bölümü için sarar.</summary>
public class DefinitionSnapshotContentDto
{
    public List<DefinitionSnapshotSectionDto> Sections { get; set; } = new();
}

public class DefinitionSnapshotSectionDto
{
    public string Name { get; set; } = string.Empty;
    public long RecordCount { get; set; }
    public byte[] Content { get; set; } = Array.Empty<byte>();
}

public static class DefinitionSnapshotSerializer
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static byte[] Serialize(DefinitionSnapshotContentDto content) =>
        JsonSerializer.SerializeToUtf8Bytes(content, Options);

    public static DefinitionSnapshotContentDto Deserialize(byte[] content) =>
        JsonSerializer.Deserialize<DefinitionSnapshotContentDto>(content, Options)
        ?? throw new InvalidOperationException("Tanım snapshot içeriği çözümlenemedi.");

    public static string ComputeHash(byte[] content) =>
        Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
}
