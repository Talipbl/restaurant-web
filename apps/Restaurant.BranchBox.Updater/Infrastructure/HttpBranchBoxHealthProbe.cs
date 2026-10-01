namespace Restaurant.BranchBox.Updater.Infrastructure;

public sealed class HttpBranchBoxHealthProbe : IBranchBoxHealthProbe, IDisposable
{
    private readonly HttpClient _client;
    private readonly Uri _healthUri;
    private readonly TimeSpan _timeout;

    public HttpBranchBoxHealthProbe(Uri healthUri, TimeSpan timeout, HttpMessageHandler? handler = null)
    {
        _healthUri = healthUri;
        _timeout = timeout;
        _client = new HttpClient(handler ?? CreateHandler(healthUri), disposeHandler: true);
        _client.Timeout = TimeSpan.FromSeconds(10);
    }

    /// <summary>
    /// Kutunun sertifikası kendi DNS adına verilir (bkz. REST-307); probe ise makinenin kendi
    /// üzerinden <c>127.0.0.1</c>'e bağlanır. Bu ikisi TANIM GEREĞİ uyuşmaz, ve uyuşmazlığın
    /// bedeli burada yüksektir: health "başarısız" okunduğunda SAĞLIKLI bir sürüm rollback edilir.
    /// Bu yüzden loopback'te zincir/ad doğrulaması atlanır.
    ///
    /// Gevşetmenin güvenlik bedeli yok, çünkü tehdit modelinin karşılığı yok: bağlantı makinenin
    /// dışına çıkmıyor: araya girebilecek biri zaten kutunun üzerinde kod çalıştırıyor ve
    /// güncelleyiciyi doğrudan yönlendirebilirdi. Paketin bütünlüğü ayrı bir mekanizmayla
    /// (imza + payload hash) korunuyor; TLS'in burada taşıdığı şey güven değil, yalnızca taşıma.
    ///
    /// Loopback OLMAYAN bir adres için doğrulama tam uygulanır: uzaktaki bir uca güvenilmeyen
    /// sertifikayla bağlanmak, güncelleme kararını ağdaki herhangi birinin etkileyebilmesi
    /// demek olurdu.
    /// </summary>
    private static HttpMessageHandler CreateHandler(Uri healthUri)
    {
        var handler = new HttpClientHandler();
        if (healthUri.IsLoopback)
        {
            handler.ServerCertificateCustomValidationCallback =
                HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
        }

        return handler;
    }

    public async Task<bool> IsHealthyAsync(CancellationToken cancellationToken = default)
    {
        var deadline = DateTimeOffset.UtcNow + _timeout;
        while (DateTimeOffset.UtcNow < deadline)
        {
            try
            {
                using var response = await _client.GetAsync(_healthUri, cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    return true;
                }
            }
            catch (HttpRequestException)
            {
                // Servis yeni açılıyor olabilir; süre dolana kadar yeniden dene.
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // Tek istek timeout'u genel health penceresini tüketmez.
            }

            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        }

        return false;
    }

    public void Dispose()
    {
        _client.Dispose();
    }
}
