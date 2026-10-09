using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Restaurant.Order.Entities;
using Restaurant.Shared.Sync;
using Volo.Abp;

namespace Restaurant.Order.Services
{
    /// <summary>
    /// Replay'de kutunun kaynak sonucundaki sipariş satırlarını okur. Satırın satış anında donan
    /// değerleri (fiyat, KDV, maliyet, seçenekler, kampanya indirimi) buradan alınır: bulut aynı
    /// satışı kendi güncel kataloğuyla yeniden hesaplarsa kesintideki her katalog değişikliği
    /// kalıcı uyuşmazlık üretir ve şubenin sıralı kuyruğu durur.
    /// </summary>
    internal static class ReplaySourceLines
    {
        /// <summary>
        /// Komutun eklediği satır: kaynak sonuçta önceki komutlarda eşleşmemiş tek satır. Varyantı,
        /// miktarı ve seçenekleri komutla tutmuyorsa ya da aday tek değilse kutu ile bulutun
        /// sözleşmesi bozulmuştur; yeniden deneme sonucu değiştirmez.
        /// </summary>
        public static JsonElement GetAddedLine(ReplayOperation replay, Guid productVariantId, decimal quantity,
            IReadOnlyList<Guid> selectedOptionIds)
        {
            var known = replay.LineMap ?? new Dictionary<int, int>();
            var candidates = Lines(replay).Where(x => !known.ContainsKey(x.GetProperty("id").GetInt32())).ToList();
            if (candidates.Count != 1 || !Matches(candidates[0], productVariantId, quantity, selectedOptionIds))
            {
                throw new BusinessException(OrderErrorCodes.ReplaySourceLineMismatch)
                    .WithData("ProductVariantId", productVariantId)
                    .WithData("CandidateCount", candidates.Count);
            }

            return candidates[0];
        }

        /// <summary>
        /// Buluttaki satırın kutudaki karşılığı: kaydedilmiş satır haritadan, bu komutun eklediği
        /// (henüz kimliği olmayan) satır haritada eşleşmemiş tek kaynak satırdan bulunur.
        /// </summary>
        public static bool TryGetSourceLine(ReplayOperation replay, OrderLine line, out JsonElement source)
        {
            source = default;
            var known = replay.LineMap ?? new Dictionary<int, int>();
            List<JsonElement> candidates;
            if (line.Id == 0)
            {
                candidates = Lines(replay).Where(x => !known.ContainsKey(x.GetProperty("id").GetInt32())).ToList();
            }
            else
            {
                var boxLineIds = known.Where(x => x.Value == line.Id).Select(x => x.Key).ToList();
                candidates = Lines(replay).Where(x => boxLineIds.Contains(x.GetProperty("id").GetInt32())).ToList();
            }

            if (candidates.Count != 1) return false;
            source = candidates[0];
            return true;
        }

        /// <summary>Alan kaynak sonuçta yoksa (eski kutu) <c>false</c>; değer <c>null</c> olabilir.</summary>
        public static bool TryGetNullableDecimal(JsonElement line, string field, out decimal? value)
        {
            value = null;
            if (!line.TryGetProperty(field, out var element)) return false;
            value = element.ValueKind == JsonValueKind.Null ? null : element.GetDecimal();
            return true;
        }

        public static decimal? GetDecimal(JsonElement line, string field)
            => line.TryGetProperty(field, out var element) && element.ValueKind == JsonValueKind.Number
                ? element.GetDecimal()
                : null;

        /// <summary>Kutunun dondurduğu seçenekler; alan kaynak sonuçta yoksa <c>null</c>.</summary>
        public static List<OrderLineModifierSelection>? GetModifiers(JsonElement line)
        {
            if (!line.TryGetProperty("selectedModifiers", out var modifiers) || modifiers.ValueKind != JsonValueKind.Array)
                return null;

            return modifiers.EnumerateArray().Select(x => new OrderLineModifierSelection(
                x.GetProperty("modifierGroupId").GetGuid(),
                x.GetProperty("modifierOptionId").GetGuid(),
                x.GetProperty("name").GetString() ?? string.Empty,
                x.GetProperty("extraCharge").GetDecimal())).ToList();
        }

        private static IEnumerable<JsonElement> Lines(ReplayOperation replay)
            => replay.SourceResult.ValueKind == JsonValueKind.Object &&
               replay.SourceResult.TryGetProperty("lines", out var lines) && lines.ValueKind == JsonValueKind.Array
                ? lines.EnumerateArray()
                : Enumerable.Empty<JsonElement>();

        private static bool Matches(JsonElement line, Guid productVariantId, decimal quantity, IReadOnlyList<Guid> selectedOptionIds)
        {
            if (line.GetProperty("productVariantId").GetGuid() != productVariantId ||
                line.GetProperty("quantity").GetDecimal() != quantity)
                return false;

            var modifiers = GetModifiers(line);
            return modifiers == null ||
                   modifiers.Select(x => x.ModifierOptionId).SequenceEqual(selectedOptionIds);
        }
    }
}
