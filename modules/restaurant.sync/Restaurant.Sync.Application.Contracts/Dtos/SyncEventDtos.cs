using System;
using System.Text.Json;

namespace Restaurant.Sync.Dtos;

/// <summary>
/// Kutunun buluta gönderdiği olay: zarf alanları, kutunun kimlik bilgisi ve gövde. Gövde
/// aggregate'in EF satır biçimindeki durumudur; bulut onu olduğu gibi okur.
/// </summary>
public class SubmitSyncEventDto
{
    public Guid? EventId { get; set; }

    public string? StreamId { get; set; }

    public long? StreamSeq { get; set; }

    public string? EventType { get; set; }

    public int? SchemaVersion { get; set; }

    public DateTime? OccurredAt { get; set; }

    public Guid? BoxId { get; set; }

    public Guid? TenantId { get; set; }

    public Guid? OrganizationUnitId { get; set; }

    public Guid? ActorUserId { get; set; }

    public Guid? TerminalId { get; set; }

    public Guid? CausationId { get; set; }

    public string? PayloadHash { get; set; }

    /// <summary>Kutunun kimlik bilgisi; zarfın parçası değildir ve özete girmez.</summary>
    public string? Credential { get; set; }

    public JsonElement Body { get; set; }
}

/// <summary>
/// Bulutun olaya yanıtı. Kabul edilmeyen ve kalıcı olmayan her yanıt kutu için "yeniden dene"
/// demektir: akış bekletildi, sıra boşluğu var ya da bağlı aggregate henüz gelmedi.
/// </summary>
public class SubmitSyncEventResultDto
{
    public bool Accepted { get; set; }

    public bool IsDuplicate { get; set; }

    public bool IsPermanentFailure { get; set; }

    public string? Error { get; set; }
}
