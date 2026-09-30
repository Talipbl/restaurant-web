using Restaurant.Sync.Runtime;
using Restaurant.Sync.Tests.Bootstrap;
using Shouldly;
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Xunit;

namespace Restaurant.Sync.Tests.IdentitySync;

/// <summary>
/// bkz. REST-297 - kimlik senkron turunun kutu ucu.
///
/// Kutu açılışında <c>IdentitySyncWorker</c> ile başlangıç aktarımı orkestratörü aynı turu
/// eşzamanlı çalıştırır; ikisi AYRI servis örneği tutar. İki tur aynı <c>IdentitySyncState</c>
/// satırını aynı <c>ConcurrencyStamp</c> ile okur, ikincinin güncellemesi sıfır satıra düşer ve
/// <c>AbpDbConcurrencyException</c> gelir (VM'de yedekten geri yüklemeden sonra gözlendi).
/// </summary>
public class IdentitySyncService_Tests : SyncIntegrationTestBase
{
    private readonly FakeBranchBoxIdentityStore _identityStore;
    private readonly FakeIdentitySyncClient _identityClient;

    public IdentitySyncService_Tests()
    {
        _identityStore = GetRequiredService<FakeBranchBoxIdentityStore>();
        _identityClient = GetRequiredService<FakeIdentitySyncClient>();

        _identityStore.Reset();
        _identityClient.Reset();
        _identityStore.Provision(Guid.NewGuid(), SyncTestData.BranchId, activationPending: false);
    }

    [Fact]
    public async Task Concurrent_Runs_From_Separate_Instances_Should_Not_Overlap()
    {
        // Durum satırı önceden var: sahadaki gibi iki tur aynı satırı güncellemeye çalışır.
        (await GetRequiredService<IdentitySyncService>().RunOnceAsync()).IsSuccess.ShouldBeTrue();

        // Worker ve orkestratör gibi iki ayrı çözümleme: servis Transient olursa her biri kendi
        // örneğini ve kendi kilidini alır; test bunu da yakalar.
        var worker = GetRequiredService<IdentitySyncService>();
        var orchestrator = GetRequiredService<IdentitySyncService>();

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _identityClient.FetchGate = gate;

        var first = Task.Run(() => worker.RunOnceAsync());
        var second = Task.Run(() => orchestrator.RunOnceAsync());

        // Kilit yoksa iki tur da kapıya ulaşır; varsa yalnız biri. İkincisine süre tanı.
        var stopwatch = Stopwatch.StartNew();
        while (_identityClient.WaitingAtGate < 2 && stopwatch.Elapsed < TimeSpan.FromSeconds(1))
        {
            await Task.Delay(20);
        }

        _identityClient.FetchGate = null;
        gate.SetResult();

        var results = await Task.WhenAll(first, second);

        _identityClient.MaxConcurrentFetches.ShouldBe(1);
        results[0].IsSuccess.ShouldBeTrue();
        results[1].IsSuccess.ShouldBeTrue();
    }
}
