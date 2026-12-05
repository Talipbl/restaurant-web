using System;
using System.Collections.Generic;

namespace Restaurant.Sync.Events;

/// <summary>
/// Olayın gövdesini çevreleyen kimlik ve sıra bilgisi. Boş olamayan alanlar telde eksik
/// gelebilsin diye <c>null</c> alabilir; doğrulama <see cref="FindEmptyFields"/> ile yapılır.
/// </summary>
public class SyncEventEnvelope
{
    public Guid? EventId { get; set; }

    /// <summary><c>&lt;EventType&gt;/&lt;aggregate kimliği&gt;</c>.</summary>
    public string? StreamId { get; set; }

    /// <summary>Akış içinde artan sıra; 1'den başlar.</summary>
    public long? StreamSeq { get; set; }

    public string? EventType { get; set; }

    public int? SchemaVersion { get; set; }

    public DateTime? OccurredAt { get; set; }

    public Guid? BoxId { get; set; }

    public Guid? TenantId { get; set; }

    public Guid? OrganizationUnitId { get; set; }

    /// <summary>Olayı doğuran kullanıcı; sistem işlemlerinde boştur.</summary>
    public Guid? ActorUserId { get; set; }

    /// <summary>Olayı doğuran terminal; terminalsiz işlemlerde boştur.</summary>
    public Guid? TerminalId { get; set; }

    /// <summary>Olayı doğuran komutun kimliği; komutsuz işlemlerde boştur.</summary>
    public Guid? CausationId { get; set; }

    /// <summary>Gövdenin <see cref="SyncEventPayloadHasher"/> ile hesaplanan özeti.</summary>
    public string? PayloadHash { get; set; }

    /// <summary>
    /// Boş olamayan alanlardan boş olanların adları. Boş tanımı: kimlikler için <c>null</c> ya da
    /// <c>Guid.Empty</c>; metin için <c>null</c> ya da yalnız boşluk; sıra ve sürüm için <c>null</c> ya da
    /// 0 ve altı; zaman için <c>null</c> ya da <c>default</c>. Telden eksik gelen sayı alanı sessizce 0
    /// olduğu için sıfır da boştur.
    /// </summary>
    public IReadOnlyList<string> FindEmptyFields()
    {
        var empty = new List<string>();

        if (IsEmpty(EventId)) empty.Add(nameof(EventId));
        if (string.IsNullOrWhiteSpace(StreamId)) empty.Add(nameof(StreamId));
        if (StreamSeq is null or <= 0) empty.Add(nameof(StreamSeq));
        if (string.IsNullOrWhiteSpace(EventType)) empty.Add(nameof(EventType));
        if (SchemaVersion is null or <= 0) empty.Add(nameof(SchemaVersion));
        if (OccurredAt is null || OccurredAt == default(DateTime)) empty.Add(nameof(OccurredAt));
        if (IsEmpty(BoxId)) empty.Add(nameof(BoxId));
        if (IsEmpty(TenantId)) empty.Add(nameof(TenantId));
        if (IsEmpty(OrganizationUnitId)) empty.Add(nameof(OrganizationUnitId));
        if (string.IsNullOrWhiteSpace(PayloadHash)) empty.Add(nameof(PayloadHash));

        return empty;
    }

    private static bool IsEmpty(Guid? value) => value is null || value == Guid.Empty;
}
