using Microsoft.Extensions.Options;
using Restaurant.Devices.Adapters;
using Restaurant.Devices.Adapters.Simulation;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Repositories;
using Restaurant.Devices.Runtime;
using Restaurant.Devices.Services;
using Restaurant.Shared.Data;
using Shouldly;
using System;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Json;
using Xunit;

namespace Restaurant.Devices.Tests.DeviceRuntime;

/// <summary>
/// bkz. REST-310 - kuyruğu fiilen ÇALIŞTIRAN katmanın testleri. Story'nin kabul kriterleri
/// birebir buradadır.
///
/// Simülatör adaptörleri konteynerde singleton olduğu için testler onların biriktirdiği duruma
/// ("kaç fiş basıldı", "cihaza kaç işlem gitti") bakabilir — çift baskı ve çift tahsilat ancak
/// böyle kanıtlanır. Davranış, paylaşılan <see cref="SimulatedDeviceOptions"/> örneği üzerinden
/// test içinde değiştirilir; <see cref="SimulatedDeviceRunner"/> ayarı çağrı anında okur.
/// </summary>
public class DeviceCommandProcessor_Tests : DevicesIntegrationTestBase
{
    private readonly DeviceCommandProcessor _processor;
    private readonly DeviceCommandQueue _queue;
    private readonly IDeviceCommandRepository _commandRepository;
    private readonly IRepository<Device, Guid> _deviceRepository;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly IJsonSerializer _json;
    private readonly SimulatedDeviceOptions _simulator;
    private readonly SimulatedPrinterAdapter _printer;
    private readonly SimulatedPaymentTerminalAdapter _terminal;

    private readonly Guid _organizationUnitId = DevicesTestData.WorkerOrganizationUnitId;

    public DeviceCommandProcessor_Tests()
    {
        _processor = GetRequiredService<DeviceCommandProcessor>();
        _queue = GetRequiredService<DeviceCommandQueue>();
        _commandRepository = GetRequiredService<IDeviceCommandRepository>();
        _deviceRepository = GetRequiredService<IRepository<Device, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _json = GetRequiredService<IJsonSerializer>();
        _simulator = GetRequiredService<IOptions<SimulatedDeviceOptions>>().Value;
        // Adaptörler konteynere sözleşmeleriyle kayıtlı (bkz. ExposeServices); somut tip kayıtlı
        // değil. Test, resolver'ın gördüğü AYNI örneği görmek zorunda — kaç fiş basıldığı ancak
        // o örnekte birikir.
        _printer = (SimulatedPrinterAdapter)GetRequiredService<IPrinterAdapter>();
        _terminal = (SimulatedPaymentTerminalAdapter)GetRequiredService<IPaymentTerminalAdapter>();
    }

    /* ========================================
     * UÇTAN UCA
     * ======================================== */

    /// <summary>Kabul kriteri 1: sıraya alınan komut worker tarafından alınır, çalıştırılır, Completed olur.</summary>
    [Fact]
    public async Task Should_Execute_Queued_Print_Command_End_To_End()
    {
        _simulator.Behavior = SimulatedBehavior.Success;

        var commandId = await EnqueuePrintAsync();

        (await _processor.ProcessNextAsync()).ShouldBeTrue();

        var command = await GetCommandAsync(commandId);
        command.Status.ShouldBe(DeviceCommandStatus.Succeeded);
        _printer.PrintedDocuments.Count.ShouldBe(1);
    }

    /// <summary>Kuyruk boşken işlenecek bir şey olmadığı bildirilmeli; döngü beklemesini buna göre ayarlar.</summary>
    [Fact]
    public async Task Should_Report_Nothing_To_Process_On_Empty_Queue()
    {
        (await _processor.ProcessNextAsync()).ShouldBeFalse();
    }

    /* ========================================
     * TEKRAR VE DEAD-LETTER
     * ======================================== */

    /// <summary>
    /// Kabul kriteri 2: kesin başarısızlık backoff ile tekrar denenir, hak bitince dead-letter'a
    /// düşer ve OTOMATİK TEKRAR EDİLMEZ.
    /// </summary>
    [Fact]
    public async Task Failed_Print_Should_Retry_Then_Dead_Letter_And_Stop()
    {
        _simulator.Behavior = SimulatedBehavior.Failure;

        var commandId = await EnqueuePrintAsync();

        // İlk deneme: kesin başarısızlık, iş kuyrukta kalır ve backoff bekler.
        await _processor.ProcessNextAsync();

        var afterFirst = await GetCommandAsync(commandId);
        afterFirst.Status.ShouldBe(DeviceCommandStatus.Failed);
        afterFirst.AttemptCount.ShouldBe(1);
        afterFirst.NextAttemptAt.ShouldNotBeNull();

        // Backoff dolmadan iş alınamaz; worker aynı cihazı döngüde dövmez.
        (await _processor.ProcessNextAsync()).ShouldBeFalse();

        // Deneme hakkını tüketmek için backoff'u geriye alıp kalan denemeleri koştur.
        for (var attempt = 2; attempt <= DeviceCommandQueue.DefaultMaxAttempts; attempt++)
        {
            await MakeClaimableNowAsync(commandId);
            (await _processor.ProcessNextAsync()).ShouldBeTrue();
        }

        var deadLettered = await GetCommandAsync(commandId);
        deadLettered.Status.ShouldBe(DeviceCommandStatus.DeadLettered);
        deadLettered.AttemptCount.ShouldBe(DeviceCommandQueue.DefaultMaxAttempts);

        // Dead-letter TERMİNALDİR: iş bir daha alınmaz.
        (await _processor.ProcessNextAsync()).ShouldBeFalse();
    }

    /// <summary>
    /// Tanınmayan sürücü komutu DÜŞÜRMEZ ve boşuna tekrar denemez: yapılandırma hatasıdır,
    /// operatörün görmesi gerekir.
    /// </summary>
    [Fact]
    public async Task Unknown_Driver_Should_Dead_Letter_Immediately()
    {
        var deviceId = await CreateDeviceAsync(DeviceKind.Printer, driverKey: "escpos-network");
        var commandId = await EnqueuePrintAsync(deviceId);

        (await _processor.ProcessNextAsync()).ShouldBeTrue();

        var command = await GetCommandAsync(commandId);
        command.Status.ShouldBe(DeviceCommandStatus.DeadLettered);
        command.LastError.ShouldContain("AdapterNotFound");

        var needingAttention = await GetNeedingAttentionAsync();
        needingAttention.ShouldContain(c => c.Id == commandId);
    }

    /* ========================================
     * BELİRSİZ SONUÇ
     * ======================================== */

    /// <summary>
    /// Kabul kriteri 3: <c>Unknown</c> sonuç veren komut ASLA otomatik tekrar edilmez ve operatör
    /// listesinde görünür. Ödemede tekrar denemek ikinci bir tahsilat demektir.
    /// </summary>
    [Fact]
    public async Task Unknown_Payment_Should_Never_Be_Retried_Automatically()
    {
        _simulator.Behavior = SimulatedBehavior.ConnectionLost;

        var deviceId = await CreateDeviceAsync(DeviceKind.PaymentTerminal);
        var commandId = await EnqueuePaymentAsync(deviceId);

        (await _processor.ProcessNextAsync()).ShouldBeTrue();

        var command = await GetCommandAsync(commandId);
        command.Status.ShouldBe(DeviceCommandStatus.Unknown);

        // Otomatik tekrar YOK: iş bir daha alınmaz ve cihaza ikinci işlem gitmez.
        (await _processor.ProcessNextAsync()).ShouldBeFalse();
        _terminal.StartedTransactionCount.ShouldBe(1);

        var needingAttention = await GetNeedingAttentionAsync();
        needingAttention.ShouldContain(c => c.Id == commandId);
    }

    /// <summary>
    /// Süre aşımı ödemede belirsizdir (mutabakata düşer), yazdırmada ise tekrar denenebilir —
    /// fazladan bir fiş katlanılır, fazladan bir tahsilat katlanılmaz.
    /// </summary>
    [Theory]
    [InlineData(DeviceKind.PaymentTerminal, DeviceCommandStatus.Unknown)]
    [InlineData(DeviceKind.Printer, DeviceCommandStatus.Failed)]
    public async Task Timeout_Should_Be_Retried_Only_For_Non_Payment_Commands(
        DeviceKind kind, DeviceCommandStatus expected)
    {
        _simulator.Behavior = SimulatedBehavior.Timeout;

        var deviceId = await CreateDeviceAsync(kind);

        var commandId = kind == DeviceKind.PaymentTerminal
            ? await EnqueuePaymentAsync(deviceId)
            : await EnqueuePrintAsync(deviceId);

        (await _processor.ProcessNextAsync()).ShouldBeTrue();

        (await GetCommandAsync(commandId)).Status.ShouldBe(expected);
    }

    /// <summary>
    /// Reddedilen ödeme KESİN bir sonuçtur ve otomatik tekrar edilmez: aynı kartı beş kez denemek
    /// anlamsızdır, karar kasiyerindir.
    /// </summary>
    [Fact]
    public async Task Declined_Payment_Should_Dead_Letter_Without_Retrying()
    {
        _simulator.Behavior = SimulatedBehavior.Failure;

        var deviceId = await CreateDeviceAsync(DeviceKind.PaymentTerminal);
        var commandId = await EnqueuePaymentAsync(deviceId);

        (await _processor.ProcessNextAsync()).ShouldBeTrue();

        (await GetCommandAsync(commandId)).Status.ShouldBe(DeviceCommandStatus.DeadLettered);
        (await _processor.ProcessNextAsync()).ShouldBeFalse();
        _terminal.StartedTransactionCount.ShouldBe(1);
    }

    /* ========================================
     * KAPANIŞ VE ÇÖKME TOPARLAMASI
     * ======================================== */

    /// <summary>
    /// Kabul kriteri 4: süreç komutun ortasında öldürülüp yeniden başlatıldığında iş NE KAYBOLUR
    /// NE DE İKİ KEZ UYGULANIR.
    ///
    /// Kapanış, komutu başarısız saymaz: kira bırakılır, deneme hakkı geri verilir ve iş hemen
    /// yeniden alınabilir hâle gelir.
    /// </summary>
    [Fact]
    public async Task Shutdown_Should_Release_Lease_Without_Losing_Or_Duplicating_The_Command()
    {
        _simulator.Behavior = SimulatedBehavior.Success;
        _simulator.Latency = TimeSpan.FromMilliseconds(500);

        var commandId = await EnqueuePrintAsync();

        using (var shutdown = new CancellationTokenSource(TimeSpan.FromMilliseconds(50)))
        {
            await _processor.ProcessNextAsync(shutdown.Token);
        }

        var afterShutdown = await GetCommandAsync(commandId);
        afterShutdown.Status.ShouldBe(DeviceCommandStatus.Pending);
        afterShutdown.LeaseOwner.ShouldBeNull();
        // Kapanış deneme hakkı yemez; yoksa beş yeniden başlatma fişi dead-letter'a düşürürdü.
        afterShutdown.AttemptCount.ShouldBe(0);
        _printer.PrintedDocuments.ShouldBeEmpty();

        // Yeniden başlatma: iş kaybolmadı ve tek bir kez basıldı.
        _simulator.Latency = TimeSpan.Zero;
        (await _processor.ProcessNextAsync()).ShouldBeTrue();

        (await GetCommandAsync(commandId)).Status.ShouldBe(DeviceCommandStatus.Succeeded);
        _printer.PrintedDocuments.Count.ShouldBe(1);
    }

    /// <summary>
    /// Kutu çöküp yeniden başladığında, önceki süreçten kalmış kiralı iş kiranın düşmesi
    /// beklenmeden toparlanır — o iki dakika boyunca kasiyerin fişi çıkmazdı.
    /// </summary>
    [Fact]
    public async Task Startup_Should_Reclaim_Commands_Left_By_A_Previous_Process()
    {
        _simulator.Behavior = SimulatedBehavior.Success;

        var commandId = await EnqueuePrintAsync();

        // Önceki süreç: aynı kutu öneki, farklı süreç kimliği.
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(_organizationUnitId);
            await _queue.ClaimNextAsync("box-test-999");
        });

        (await GetCommandAsync(commandId)).Status.ShouldBe(DeviceCommandStatus.Claimed);

        // Kira hâlâ geçerli olduğu için toparlama olmadan iş alınamaz.
        (await _processor.ProcessNextAsync()).ShouldBeFalse();

        (await _processor.ReclaimOrphanedAsync()).ShouldBe(1);

        (await _processor.ProcessNextAsync()).ShouldBeTrue();
        (await GetCommandAsync(commandId)).Status.ShouldBe(DeviceCommandStatus.Succeeded);
    }

    /* ========================================
     * HEARTBEAT DİKİŞİ
     * ======================================== */

    /// <summary>
    /// Heartbeat'in bildireceği derinlik, kuyruktaki gerçek bekleyen komut sayısıyla uyuşur.
    /// Heartbeat'in gönderimi bu testin kapsamı dışındadır.
    /// </summary>
    [Fact]
    public async Task Queue_Depth_Should_Match_The_Real_Pending_Command_Count()
    {
        _simulator.Behavior = SimulatedBehavior.Success;

        var depthProvider = GetRequiredService<IQueueDepthProvider>();

        (await depthProvider.GetQueueDepthAsync()).ShouldBe(0);

        await EnqueuePrintAsync();
        await EnqueuePrintAsync();

        (await depthProvider.GetQueueDepthAsync()).ShouldBe(2);

        await _processor.ProcessNextAsync();

        // Tamamlanan iş derinlikten düşer; birikme sağlık göstergesidir.
        (await depthProvider.GetQueueDepthAsync()).ShouldBe(1);
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private async Task<Guid> EnqueuePrintAsync(Guid? deviceId = null)
    {
        var targetDeviceId = deviceId ?? await CreateDeviceAsync(DeviceKind.Printer);

        var document = new PrintDocument
        {
            Kind = PrintDocumentKind.CustomerReceipt,
            Elements = { PrintElement.Text("Test") }
        };

        return await EnqueueAsync(targetDeviceId, DeviceCommandType.Print, _json.Serialize(document));
    }

    private async Task<Guid> EnqueuePaymentAsync(Guid deviceId)
    {
        var request = new PaymentRequest
        {
            ClientRequestId = "yok-sayılacak",
            Amount = 120.50m,
            Currency = "TRY"
        };

        return await EnqueueAsync(deviceId, DeviceCommandType.StartPayment, _json.Serialize(request));
    }

    private async Task<Guid> EnqueueAsync(Guid deviceId, DeviceCommandType type, string payload)
    {
        var commandId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(_organizationUnitId);

            var command = await _queue.EnqueueAsync(deviceId, type, $"idem-{Guid.NewGuid():N}", payload);

            commandId = command.Id;
        });

        return commandId;
    }

    private async Task<Guid> CreateDeviceAsync(
        DeviceKind kind, string driverKey = DevicesTestData.SimulatorDriverKey)
    {
        var deviceId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(_organizationUnitId);

            await _deviceRepository.InsertAsync(
                new Device(deviceId, _organizationUnitId, Guid.NewGuid(), kind, $"{kind}", driverKey, null),
                autoSave: true);
        });

        return deviceId;
    }

    private async Task<DeviceCommand> GetCommandAsync(Guid commandId)
    {
        DeviceCommand? command = null;

        await WithUnitOfWorkAsync(async () =>
        {
            command = await _commandRepository.GetAsync(commandId);
        });

        return command!;
    }

    private async Task<System.Collections.Generic.List<DeviceCommand>> GetNeedingAttentionAsync()
    {
        System.Collections.Generic.List<DeviceCommand>? result = null;

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(_organizationUnitId);
            result = await _queue.GetNeedingAttentionAsync();
        });

        return result!;
    }

    /// <summary>
    /// Backoff'u beklemek yerine zamanı geriye alır. Alternatif, testin gerçek saniyeleri
    /// beklemesiydi — o da testi hem yavaş hem kırılgan yapardı.
    /// </summary>
    private async Task MakeClaimableNowAsync(Guid commandId)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var command = await _commandRepository.GetAsync(commandId);

            typeof(DeviceCommand)
                .GetProperty(nameof(DeviceCommand.NextAttemptAt))!
                .GetSetMethod(nonPublic: true)!
                .Invoke(command, new object?[] { DateTime.Now.AddMinutes(-1) });

            await _commandRepository.UpdateAsync(command, autoSave: true);
        });
    }
}
