using System;
using System.Collections.Generic;
using Restaurant.Sync.Bootstrap;

namespace Restaurant.Sync.Events;

/// <summary>
/// Bulutun bir olay için verdiği karar. Kararı uygulamak (tablolara yansıtma, bekletme, ret
/// kaydı) bu sınıfın işi değildir.
/// </summary>
public sealed class SyncEventReadDecision
{
    private static readonly IReadOnlyList<string> None = Array.Empty<string>();

    public SyncEventReadOutcome Outcome { get; private init; }

    /// <summary><see cref="SyncErrorCodes"/> sabiti; <see cref="SyncEventReadOutcome.Applicable"/> kararında boştur.</summary>
    public string? ReasonCode { get; private init; }

    /// <summary>Zarfta boş olan alanların adları (<see cref="SyncErrorCodes.EventEnvelopeInvalid"/>).</summary>
    public IReadOnlyList<string> InvalidEnvelopeFields { get; private init; } = None;

    /// <summary>
    /// Bekletmeye neden olan alanlar. Kök alanı <c>Code</c>, owned koleksiyondaki çocuk alanı
    /// <c>Items[1].Label</c>, owned tekil referanstaki alan <c>BillingAddress.Street</c> biçiminde yazılır.
    /// </summary>
    public IReadOnlyList<string> MissingFields { get; private init; } = None;

    /// <summary>Gövdede eksik olduğu için işaretteki varsayılan değerle doldurulan alanlar (aynı yazım biçimi).</summary>
    public IReadOnlyList<string> DefaultedFields { get; private init; } = None;

    /// <summary>Gövdede eksik olduğu için <c>null</c> ile doldurulan alanlar (aynı yazım biçimi).</summary>
    public IReadOnlyList<string> NulledFields { get; private init; } = None;

    /// <summary>Bugünkü şema sürümündeki, eksikleri doldurulmuş gövde; yalnız uygulanabilir kararda dolu.</summary>
    public BootstrapRow? Body { get; private init; }

    public static SyncEventReadDecision Applicable(
        BootstrapRow body,
        IReadOnlyList<string> defaulted,
        IReadOnlyList<string> nulled)
        => new()
        {
            Outcome = SyncEventReadOutcome.Applicable,
            Body = body,
            DefaultedFields = defaulted,
            NulledFields = nulled
        };

    public static SyncEventReadDecision Hold(IReadOnlyList<string> missing)
        => new()
        {
            Outcome = SyncEventReadOutcome.Hold,
            ReasonCode = SyncErrorCodes.EventFieldMissing,
            MissingFields = missing
        };

    public static SyncEventReadDecision Transient(string reasonCode)
        => new() { Outcome = SyncEventReadOutcome.TransientReject, ReasonCode = reasonCode };

    public static SyncEventReadDecision Permanent(string reasonCode, IReadOnlyList<string>? invalidEnvelopeFields = null)
        => new()
        {
            Outcome = SyncEventReadOutcome.PermanentReject,
            ReasonCode = reasonCode,
            InvalidEnvelopeFields = invalidEnvelopeFields ?? None
        };
}
