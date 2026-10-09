namespace Restaurant.Shared.Sync;

/// <summary>
/// Owned çocuğun, veritabanları arasında aynı kalan eşleme anahtarını işaretleyen model
/// annotation'ının adı. Çocuğun kendi birincil anahtarı her veritabanında yerel üretildiğinde
/// (identity), yukarı kanal projeksiyonu çocukları bu alanla eşler.
/// </summary>
public static class SyncMatchKeyAnnotation
{
    public const string Name = "Restaurant:SyncMatchKey";
}
