using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Shared.Sync;

/// <param name="Attachments">
/// Kutunun komut çalışırken eklediği, komut sonucunda olmayan veriler (ör. satır eklerken dondurulan
/// tüketim planı). Eski kutudan gelen komutta <c>null</c>.
/// </param>
/// <param name="LineMap">
/// Kutunun sipariş satırı kimliğinden buluttaki satır kimliğine, bu siparişin önceki komutlarında
/// eşleşmiş satırlar. Kaynak sonuçta haritada olmayan satır bu komutun eklediği satırdır.
/// </param>
public sealed record ReplayOperation(Guid CommandId, Guid AggregateId, DateTime OccurredAt, JsonElement SourceResult,
    IReadOnlyDictionary<string, JsonElement>? Attachments = null, IReadOnlyDictionary<int, int>? LineMap = null);

public interface IReplayContext
{
    ReplayOperation? Current { get; }
    IDisposable Change(ReplayOperation operation);
}

/// <summary>Yalnız doğrulanmış bulut replay yürütücüsü açar; iç içe çağrılarda bağlam geri yüklenir.</summary>
public sealed class ReplayContext : IReplayContext, ISingletonDependency
{
    private static readonly AsyncLocal<ReplayOperation?> Slot = new();
    private static readonly AsyncLocal<DateTime?> CapturedTime = new();
    private static readonly AsyncLocal<Dictionary<string, List<JsonElement>>?> CapturedAttachments = new();
    private static readonly AsyncLocal<Dictionary<string, int>?> AttachmentCursor = new();
    public static ReplayOperation? Operation => Slot.Value;
    public static DateTime GetOperationTime(Volo.Abp.Timing.IClock clock)
        => CurrentOperationTime ?? clock.Now;

    /// <summary>Senkron komutu (kutuda yakalama, bulutta replay) kapsamındaysa operasyon zamanı; değilse null.</summary>
    public static DateTime? CurrentOperationTime => Slot.Value?.OccurredAt ?? CapturedTime.Value;

    public static IDisposable CaptureTime(DateTime time)
    {
        var previous = CapturedTime.Value;
        CapturedTime.Value = time;
        return new Restore(() => CapturedTime.Value = previous);
    }
    /// <summary>
    /// Kutuda: komut çalışırken eklenti toplamayı açar (<c>SyncCommandInterceptor</c>). Eklentiler
    /// komutla birlikte outbox'a yazılır ve bulut replay'inde <see cref="TryTakeAttachment"/> ile okunur.
    /// </summary>
    public static IDisposable CaptureAttachments()
    {
        var previous = CapturedAttachments.Value;
        CapturedAttachments.Value = new Dictionary<string, List<JsonElement>>(StringComparer.Ordinal);
        return new Restore(() => CapturedAttachments.Value = previous);
    }

    /// <summary>Toplama açıksa değeri anahtarın listesine ekler; açık değilse (bulut, test) hiçbir şey yapmaz.</summary>
    public static void Attach(string key, JsonElement value)
    {
        var attachments = CapturedAttachments.Value;
        if (attachments == null)
        {
            return;
        }

        if (!attachments.TryGetValue(key, out var values))
        {
            attachments[key] = values = new List<JsonElement>();
        }

        values.Add(value);
    }

    /// <summary>Toplanan eklentiler; her anahtar bir JSON dizisidir. Hiç eklenti yoksa <c>null</c>.</summary>
    public static IReadOnlyDictionary<string, JsonElement>? CapturedAttachmentsSnapshot =>
        CapturedAttachments.Value is { Count: > 0 } attachments
            ? attachments.ToDictionary(x => x.Key, x => JsonSerializer.SerializeToElement(x.Value), StringComparer.Ordinal)
            : null;

    /// <summary>
    /// Bulut replay'inde anahtarın SIRADAKİ eklentisini verir; aynı komutta ikinci çağrı ikinci
    /// elemanı döner. Replay yoksa, komut eklenti taşımıyorsa ya da liste bittiyse <c>false</c>.
    /// </summary>
    public static bool TryTakeAttachment(string key, out JsonElement value)
    {
        value = default;
        var operation = Slot.Value;
        if (operation?.Attachments == null || !operation.Attachments.TryGetValue(key, out var list) ||
            list.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        // Sözlük Change()'te kurulur: async bir çağrının içinde AsyncLocal'a atanan değer çağırana
        // geri akmaz, ikinci işleyici aynı elemanı yeniden alırdı. Burada yalnız içeriği değişir.
        var cursor = AttachmentCursor.Value;
        if (cursor == null)
        {
            return false;
        }

        var index = cursor.TryGetValue(key, out var taken) ? taken : 0;
        if (index >= list.GetArrayLength())
        {
            return false;
        }

        value = list[index];
        cursor[key] = index + 1;
        return true;
    }

    public ReplayOperation? Current => Slot.Value;

    public IDisposable Change(ReplayOperation operation)
    {
        var previous = Slot.Value;
        var previousCursor = AttachmentCursor.Value;
        Slot.Value = operation;
        AttachmentCursor.Value = new Dictionary<string, int>(StringComparer.Ordinal);
        return new Restore(() =>
        {
            Slot.Value = previous;
            AttachmentCursor.Value = previousCursor;
        });
    }

    private sealed class Restore(Action restore) : IDisposable
    {
        private Action? _restore = restore;
        public void Dispose() => Interlocked.Exchange(ref _restore, null)?.Invoke();
    }
}
