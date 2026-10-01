using System.Globalization;

namespace Restaurant.BranchBox.UpdateAgent;

/// <summary>
/// bkz. REST-331 Faz 3 - bakım penceresi, kiracının saat diliminde. Pencere gece yarısını
/// geçebilir (23:00–05:00). Başlangıç ile bitiş eşitse pencere KAPALIDIR: "her an" yanlışlıkla
/// yazılmış bir ayar, gün ortasında güncellemeye izin vermemeli.
/// </summary>
public static class MaintenanceWindow
{
    public static bool IsOpen(DateTime utcNow, string start, string end, string timeZoneId)
    {
        if (!TryParse(start, out var from) || !TryParse(end, out var to) || from == to)
        {
            return false;
        }

        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), Resolve(timeZoneId));
        var time = local.TimeOfDay;

        return from < to
            ? time >= from && time < to
            : time >= from || time < to;
    }

    /// <summary>
    /// IANA ("Europe/Istanbul") ve Windows ("Turkey Standard Time") kimlikleri kabul edilir.
    /// Tanınmayan kimlik UTC sayılır: pencere kayar ama kurulum hiç durmaz, ayar düzeltilince döner.
    /// </summary>
    private static TimeZoneInfo Resolve(string timeZoneId)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException
                                              or ArgumentException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    private static bool TryParse(string value, out TimeSpan result) =>
        TimeSpan.TryParseExact(value, @"hh\:mm", CultureInfo.InvariantCulture, out result);
}
