using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Restaurant.Devices.Certificates;

namespace Restaurant.BranchBox.Security.Certificates;

/// <summary>Kutunun LAN sertifikası döngüsünün ayarları (<c>BranchBox:Certificates</c>).</summary>
public sealed class BranchBoxLanCertificateOptions
{
    public const string SectionName = "BranchBox:Certificates";

    /// <summary>
    /// A kaydına yazılacak adres. Boşsa varsayılan ağ geçidi olan ilk özel IPv4 arayüzünden
    /// bulunur; birden çok ağ kartlı kutuda (ör. yazıcı VLAN'ı) açıkça verilmeli.
    /// </summary>
    public string? LanAddress { get; set; }

    /// <summary>Bitişe bu kadar gün kala yeni anahtar + CSR üretilir.</summary>
    public int RenewBeforeDays { get; set; } = BranchBoxCertificateConsts.RenewBeforeDays;

    /// <summary>Yapacak iş yokken yoklama aralığı.</summary>
    public TimeSpan IdlePollInterval { get; set; } = TimeSpan.FromHours(6);

    /// <summary>CSR gönderilmiş, sertifika bekleniyorken yoklama aralığı.</summary>
    public TimeSpan PendingPollInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Bulut talebi kalıcı başarısız saydığında YENİ anahtarla yeniden denemeden önceki bekleme.
    /// Hemen denemek otoritenin hız sınırını yerdi.
    /// </summary>
    public TimeSpan FailedRequestRetryDelay { get; set; } = TimeSpan.FromHours(6);

    public void Validate()
    {
        if (RenewBeforeDays < 1 || IdlePollInterval <= TimeSpan.Zero || PendingPollInterval <= TimeSpan.Zero ||
            FailedRequestRetryDelay <= TimeSpan.Zero)
        {
            throw new InvalidOperationException($"{SectionName} ayarları geçersiz.");
        }

        if (!string.IsNullOrWhiteSpace(LanAddress) && !BranchBoxCertificateInspector.IsPrivateLanAddress(LanAddress))
        {
            throw new InvalidOperationException($"{SectionName}:{nameof(LanAddress)} özel bir IPv4 adresi olmalıdır.");
        }
    }
}

/// <summary>Kutunun şube LAN'ındaki IPv4 adresi.</summary>
public interface IBranchBoxLanAddressResolver
{
    string? Resolve();

    /// <summary>Terminallerin ulaşabileceği bütün özel IPv4 adresleri; ilk eleman <see cref="Resolve"/> ile aynıdır.</summary>
    IReadOnlyList<string> ResolveAll();
}

public sealed class BranchBoxLanAddressResolver : IBranchBoxLanAddressResolver
{
    private readonly BranchBoxLanCertificateOptions _options;

    public BranchBoxLanAddressResolver(Microsoft.Extensions.Options.IOptions<BranchBoxLanCertificateOptions> options)
    {
        _options = options.Value;
    }

    /// <summary>
    /// Yapılandırılmış adres, yoksa varsayılan ağ geçidi olan (terminallerin göreceği) ilk
    /// arayüzün özel IPv4 adresi. Sanal/loopback arayüzler atlanır.
    /// </summary>
    public string? Resolve()
    {
        return ResolveAll().FirstOrDefault();
    }

    public IReadOnlyList<string> ResolveAll()
    {
        if (!string.IsNullOrWhiteSpace(_options.LanAddress))
        {
            return new[] { _options.LanAddress };
        }

        var addresses = new List<string>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up ||
                nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
            {
                continue;
            }

            var properties = nic.GetIPProperties();
            if (!properties.GatewayAddresses.Any(x => x.Address.AddressFamily == AddressFamily.InterNetwork &&
                                                      !x.Address.Equals(IPAddress.Any)))
            {
                continue;
            }

            addresses.AddRange(properties.UnicastAddresses
                .Select(x => x.Address)
                .Where(x => x.AddressFamily == AddressFamily.InterNetwork &&
                            BranchBoxCertificateInspector.IsPrivateLanAddress(x.ToString()))
                .Select(x => x.ToString())
                .Where(x => !addresses.Contains(x)));
        }

        return addresses;
    }
}

/// <summary>
/// Verilen zincirin kutuda sunulabilir olduğunu doğrular: güvenilir köke zincirlenir, adı ve
/// süresi tutar. Testler kendi köklerini verir.
/// </summary>
public class BranchBoxLanCertificateChainValidator
{
    /// <returns>Geçerliyse null; değilse hata kodu.</returns>
    public virtual string? Validate(X509Certificate2 leaf, X509Certificate2Collection intermediates, string hostName, DateTime utcNow)
    {
        if (!leaf.MatchesHostname(hostName, allowWildcards: false))
        {
            return BranchBoxCertificateErrorCodes.HostNameMismatch;
        }

        if (utcNow < leaf.NotBefore.ToUniversalTime() || utcNow >= leaf.NotAfter.ToUniversalTime())
        {
            return BranchBoxCertificateErrorCodes.ChainInvalid;
        }

        using var chain = new X509Chain();
        // Şube hattı kesik olabilir; iptal listesine ulaşamamak sertifikayı reddettirmemeli.
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationTime = utcNow;
        chain.ChainPolicy.ExtraStore.AddRange(intermediates);
        ConfigureTrust(chain.ChainPolicy);

        return chain.Build(leaf) ? null : BranchBoxCertificateErrorCodes.ChainInvalid;
    }

    /// <summary>Varsayılan: işletim sisteminin kök deposu (terminaller de onu kullanır).</summary>
    protected virtual void ConfigureTrust(X509ChainPolicy policy)
    {
    }
}

/// <summary>
/// Yeni çifti etkinleştirmeden ÖNCE gerçek bir TLS sunucu el sıkışmasından geçirir.
///
/// <para>
/// Sebep bilinen bir tuzak: PEM'den yüklenen anahtar Windows'ta ephemeral kalır ve Schannel onu
/// sunucu sertifikası olarak reddeder; sertifika geçerli göründüğü için hata yanıltıcıdır (bkz.
/// CLAUDE.md). Kestrel'in kullandığı yükleyiciyle (<see cref="BranchBoxCertificateProvider.LoadFromPem"/>)
/// yüklenip loopback'te el sıkışamayan çift etkinleşmez; kutu mevcut sertifikasında kalır.
/// </para>
/// </summary>
public class BranchBoxLanCertificateHandshakeProbe
{
    public virtual async Task<bool> CanServeAsync(string certificatePath, string keyPath, CancellationToken cancellationToken)
    {
        using var certificate = BranchBoxCertificateProvider.LoadFromPem(certificatePath, keyPath);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var serverTask = Task.Run(async () =>
            {
                using var serverClient = await listener.AcceptTcpClientAsync(timeout.Token);
                await using var server = new SslStream(serverClient.GetStream());
                await server.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                {
                    ServerCertificate = certificate
                }, timeout.Token);
            }, timeout.Token);

            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, port, timeout.Token);
            await using var sslClient = new SslStream(client.GetStream());

            // Güven zinciri burada ölçülmez (ayrı doğrulandı); ölçülen, anahtarın TLS'te kullanılabildiği.
            await sslClient.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = certificate.GetNameInfo(X509NameType.DnsName, false),
                RemoteCertificateValidationCallback = (_, presented, _, _) =>
                    presented is not null && presented.GetCertHashString() == certificate.GetCertHashString()
            }, timeout.Token);

            await serverTask;
            return true;
        }
        catch (Exception exception) when (exception is AuthenticationException or IOException or SocketException
                                              or OperationCanceledException or System.ComponentModel.Win32Exception
                                              or System.Security.Cryptography.CryptographicException)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return false;
        }
        finally
        {
            listener.Stop();
        }
    }
}
