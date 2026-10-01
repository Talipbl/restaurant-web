namespace Restaurant.BranchBox.Updater;

/// <summary>
/// bkz. REST-331 Faz 3 - kutuda açık kasa oturumu var; güncelleme şimdi yapılamaz.
///
/// <para>
/// Ayrı tip olmasının sebebi çağıranın ayrımıdır: bu bir ARIZA değil ERTELEMEDİR. Kontrol servis
/// durdurulduktan sonra tekrar edildiği için bu hata eski sürüme dönüşle de sonuçlanabilir; o
/// dönüş de arıza sayılmamalıdır (bkz. <c>UpdaterExitCodes.Deferred</c>).
/// </para>
/// </summary>
public sealed class BranchBoxNotQuiescentException : InvalidOperationException
{
    public BranchBoxNotQuiescentException(long openSessionCount)
        : base($"Güncelleme reddedildi: {openSessionCount} açık kasa oturumu var.")
    {
        OpenSessionCount = openSessionCount;
    }

    public long OpenSessionCount { get; }
}
