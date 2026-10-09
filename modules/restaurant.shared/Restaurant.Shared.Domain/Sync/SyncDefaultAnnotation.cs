namespace Restaurant.Shared.Sync;

/// <summary>
/// Alanın "olayda eksik gelirse bu değeri al" bilgisini taşıyan model annotation'ının adı.
/// Yazan (EF projeleri) ve okuyan (Sync.Domain) aynı adı kullanır; ad tek yerde durur.
/// </summary>
public static class SyncDefaultAnnotation
{
    public const string Name = "Restaurant:SyncDefault";
}
