using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Restaurant.BranchBox.Updater.Infrastructure;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Updater.Tests;

/// <summary>
/// Health probe'un TLS davranışı. Kutunun sertifikası kendi DNS adına verilir (bkz. REST-307);
/// probe ise makinenin kendi üzerinden 127.0.0.1'e bağlanır. Bu ikisi tanım gereği uyuşmaz ve
/// uyuşmazlık sessizce "sağlıksız" olarak okunursa SAĞLIKLI bir sürüm rollback edilir.
///
/// Testler gerçek bir TLS el sıkışması yapar; <c>HttpClientHandler</c>'ın sertifika davranışını
/// taklit etmek, tam da doğrulanması gereken şeyi taklit etmek olurdu.
/// </summary>
public sealed class HealthProbeTests
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Kutunun kendi sertifikası loopback ADRESİNE ait değildir; probe yine de sağlıklı görmelidir.
    /// </summary>
    [Fact]
    public async Task Loopback_Health_Should_Succeed_With_A_Certificate_Issued_To_Another_Name()
    {
        using var server = TlsHealthServer.Start("sube-01.ornek.com", respondWith: HttpStatusCode.OK);

        using var probe = new HttpBranchBoxHealthProbe(server.HealthUri, ProbeTimeout);

        (await probe.IsHealthyAsync()).ShouldBeTrue();
    }

    /// <summary>
    /// Sertifika atlanıyor diye HER şey sağlıklı sayılmamalı: sunucu ayakta ama sağlıksız
    /// cevap veriyorsa rollback tetiklenmelidir.
    /// </summary>
    [Fact]
    public async Task Unhealthy_Response_Should_Still_Fail_Over_Loopback()
    {
        using var server = TlsHealthServer.Start(
            "sube-01.ornek.com",
            respondWith: HttpStatusCode.ServiceUnavailable);

        using var probe = new HttpBranchBoxHealthProbe(server.HealthUri, ProbeTimeout);

        (await probe.IsHealthyAsync()).ShouldBeFalse();
    }

    /// <summary>
    /// Gevşetme YALNIZCA loopback'e özeldir. Uzak bir adrese güvenilmeyen sertifikayla bağlanmak,
    /// güncelleme kararını ağdaki herhangi birinin etkileyebilmesi demek olurdu.
    /// </summary>
    [Fact]
    public async Task Remote_Host_Should_Still_Validate_The_Certificate()
    {
        using var server = TlsHealthServer.Start("sube-01.ornek.com", respondWith: HttpStatusCode.OK);

        // Aynı dinleyici, loopback OLMAYAN bir adla adreslenirse doğrulama uygulanmalıdır.
        var remoteUri = new Uri($"https://localtest.me:{server.Port}/health");
        using var probe = new HttpBranchBoxHealthProbe(remoteUri, ProbeTimeout);

        (await probe.IsHealthyAsync()).ShouldBeFalse();
    }

    /// <summary>Hiç dinleyen yoksa sağlıksızdır - bağlantı reddi süresiz beklemeye dönüşmemeli.</summary>
    [Fact]
    public async Task Closed_Port_Should_Report_Unhealthy_Within_The_Timeout()
    {
        var port = TlsHealthServer.ReserveClosedPort();
        using var probe = new HttpBranchBoxHealthProbe(
            new Uri($"https://127.0.0.1:{port}/health"),
            ProbeTimeout);

        (await probe.IsHealthyAsync()).ShouldBeFalse();
    }

    /// <summary>
    /// Ham TCP + <see cref="SslStream"/> üzerine kurulu asgari HTTPS dinleyicisi. Kestrel yerine
    /// bu tercih edildi: test projesine ASP.NET bağımlılığı eklemeden gerçek bir el sıkışması
    /// üretiyor ve doğrulanan şey zaten HTTP değil, TLS.
    /// </summary>
    private sealed class TlsHealthServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly X509Certificate2 _certificate;
        private readonly CancellationTokenSource _cancellation = new();

        private TlsHealthServer(TcpListener listener, X509Certificate2 certificate, HttpStatusCode respondWith)
        {
            _listener = listener;
            _certificate = certificate;
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            _ = AcceptLoopAsync(respondWith);
        }

        public int Port { get; }

        public Uri HealthUri => new($"https://127.0.0.1:{Port}/health");

        public static TlsHealthServer Start(string subjectName, HttpStatusCode respondWith)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return new TlsHealthServer(listener, CreateSelfSignedCertificate(subjectName), respondWith);
        }

        public static int ReserveClosedPort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        private static X509Certificate2 CreateSelfSignedCertificate(string subjectName)
        {
            using var key = RSA.Create(2048);
            var request = new CertificateRequest(
                $"CN={subjectName}",
                key,
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);

            var subjectAlternativeName = new SubjectAlternativeNameBuilder();
            subjectAlternativeName.AddDnsName(subjectName);
            request.CertificateExtensions.Add(subjectAlternativeName.Build());

            var certificate = request.CreateSelfSigned(
                DateTimeOffset.UtcNow.AddDays(-1),
                DateTimeOffset.UtcNow.AddDays(1));

            // Windows'ta SslStream sunucu sertifikasının özel anahtarını ancak kalıcı bir
            // temsilden okuyabiliyor; export/import bunu sağlar.
            return X509CertificateLoader.LoadPkcs12(
                certificate.Export(X509ContentType.Pfx),
                password: null,
                X509KeyStorageFlags.Exportable);
        }

        private async Task AcceptLoopAsync(HttpStatusCode respondWith)
        {
            while (!_cancellation.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync(_cancellation.Token);
                }
                catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException or SocketException)
                {
                    return;
                }

                _ = HandleAsync(client, respondWith);
            }
        }

        private async Task HandleAsync(TcpClient client, HttpStatusCode respondWith)
        {
            using (client)
            {
                try
                {
                    await using var ssl = new SslStream(client.GetStream(), leaveInnerStreamOpen: false);
                    await ssl.AuthenticateAsServerAsync(_certificate, false, checkCertificateRevocation: false);

                    var buffer = new byte[4096];
                    _ = await ssl.ReadAsync(buffer, _cancellation.Token);

                    var response = Encoding.ASCII.GetBytes(
                        $"HTTP/1.1 {(int)respondWith} {respondWith}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                    await ssl.WriteAsync(response, _cancellation.Token);
                    await ssl.FlushAsync(_cancellation.Token);
                }
                catch
                {
                    // El sıkışması reddedilmiş olabilir; testin doğruladığı şey tam da budur.
                }
            }
        }

        public void Dispose()
        {
            _cancellation.Cancel();
            _listener.Stop();
            _certificate.Dispose();
            _cancellation.Dispose();
        }
    }
}
