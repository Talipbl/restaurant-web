using System;

namespace Restaurant.Sync.Entities;

/// <summary>
/// Kanal durum kayıtlarının "son başarılı turdaki yazılım sürümü" alanı için ortak kural: değer
/// sütun uzunluğuna kısaltılır, boş değer <c>null</c> sayılır.
/// </summary>
internal static class SyncSoftwareVersion
{
    public static string? Normalize(string? version, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return null;
        }

        var trimmed = version.Trim();

        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    public static bool IsChanged(string? recorded, string? current, int maxLength) =>
        !string.Equals(recorded, Normalize(current, maxLength), StringComparison.Ordinal);
}
