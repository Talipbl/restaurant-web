using System;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.SiteController.Devices;
using Restaurant.SiteController.Devices.Simulation;
using Shouldly;
using Xunit;

namespace Restaurant.SiteController.Tests.Devices;

/// <summary>
/// Cihaz adaptörü sözleşmelerinin ve simülatörün davranış testleri. Donanım gerektirmez;
/// amaç, gerçek cihazla üretilmesi zor olan arıza senaryolarının sistemde nasıl göründüğünü
/// sabitlemek.
/// </summary>
public class SimulatedDeviceAdapter_Tests
{
    private static readonly DateTime FixedNow = new(2026, 9, 3, 12, 0, 0, DateTimeKind.Utc);

    private static SimulatedDeviceRunner Runner(SimulatedBehavior behavior, TimeSpan? latency = null)
        => new(new SimulatedDeviceOptions { Behavior = behavior, Latency = latency ?? TimeSpan.Zero }, () => FixedNow);

    /* ========================================
     * SONUÇ SEMANTİĞİ
     * ======================================== */

    [Fact]
    public async Task Printer_Should_Report_Success_And_Record_Document()
    {
        var printer = new SimulatedPrinterAdapter(Runner(SimulatedBehavior.Success));

        var result = await printer.PrintAsync(NewDocument());

        result.Status.ShouldBe(DeviceCommandStatus.Succeeded);
        result.IsConclusive.ShouldBeTrue();
        printer.PrintedDocuments.Count.ShouldBe(1);
    }

    /// <summary>Kesin başarısızlık (kâğıt yok) güvenle tekrarlanabilir; fiş çıkmamıştır.</summary>
    [Fact]
    public async Task Printer_Failure_Should_Be_Conclusive_And_Print_Nothing()
    {
        var printer = new SimulatedPrinterAdapter(Runner(SimulatedBehavior.Failure));

        var result = await printer.PrintAsync(NewDocument());

        result.Status.ShouldBe(DeviceCommandStatus.Failed);
        result.IsConclusive.ShouldBeTrue();
        printer.PrintedDocuments.ShouldBeEmpty();
    }

    /// <summary>Timeout ve bağlantı kopması BELİRSİZDİR - "başarısız" ile aynı kefeye konamaz.</summary>
    [Theory]
    [InlineData(SimulatedBehavior.Timeout, DeviceCommandStatus.TimedOut)]
    [InlineData(SimulatedBehavior.ConnectionLost, DeviceCommandStatus.Unknown)]
    public async Task Inconclusive_Outcomes_Should_Not_Be_Reported_As_Conclusive(
        SimulatedBehavior behavior, DeviceCommandStatus expected)
    {
        var printer = new SimulatedPrinterAdapter(Runner(behavior));

        var result = await printer.PrintAsync(NewDocument());

        result.Status.ShouldBe(expected);
        result.IsConclusive.ShouldBeFalse();
        result.IsSuccess.ShouldBeFalse();
    }

    /// <summary>
    /// Geç başarı: çağıran timeout görür ama fiş FİİLEN ÇIKMIŞTIR. Timeout'u körlemesine tekrar
    /// denemenin neden çift fiş ürettiğini gösteren senaryo budur.
    /// </summary>
    [Fact]
    public async Task LateSuccess_Should_Look_Like_Timeout_But_Actually_Print()
    {
        var printer = new SimulatedPrinterAdapter(Runner(SimulatedBehavior.LateSuccess));

        var result = await printer.PrintAsync(NewDocument());

        result.Status.ShouldBe(DeviceCommandStatus.TimedOut);
        printer.PrintedDocuments.Count.ShouldBe(1);
    }

    /* ========================================
     * İPTAL (CANCELLATION)
     * ======================================== */

    /// <summary>
    /// İptal sessizce bir sonuca çevrilmez; yukarı çıkar. Aksi hâlde üst katman "komut gönderildi
    /// mi" sorusunu cevaplayamaz.
    /// </summary>
    [Fact]
    public async Task Cancellation_Should_Propagate_Instead_Of_Becoming_A_Result()
    {
        var printer = new SimulatedPrinterAdapter(Runner(SimulatedBehavior.Success, TimeSpan.FromSeconds(5)));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            async () => await printer.PrintAsync(NewDocument(), cts.Token));

        printer.PrintedDocuments.ShouldBeEmpty();
    }

    /* ========================================
     * PARA ÇEKMECESİ
     * ======================================== */

    [Fact]
    public async Task CashDrawer_Should_Count_Only_Actual_Openings()
    {
        var drawer = new SimulatedCashDrawerAdapter(Runner(SimulatedBehavior.Failure));

        var result = await drawer.OpenAsync();

        result.IsSuccess.ShouldBeFalse();
        drawer.OpenCount.ShouldBe(0);
    }

    /* ========================================
     * ÖDEME - ÇİFT TAHSİLAT
     * ======================================== */

    /// <summary>Kabul kriteri: aynı idempotency anahtarıyla ikinci çağrı cihaza YENİ işlem göndermez.</summary>
    [Fact]
    public async Task Payment_Should_Not_Start_A_Second_Transaction_For_Same_ClientRequestId()
    {
        var terminal = new SimulatedPaymentTerminalAdapter(Runner(SimulatedBehavior.Success), () => FixedNow);
        var request = NewPaymentRequest("req-1");

        var first = await terminal.StartPaymentAsync(request);
        var second = await terminal.StartPaymentAsync(request);

        first.Outcome.ShouldBe(PaymentOutcome.Approved);
        second.Outcome.ShouldBe(PaymentOutcome.Approved);
        second.ProviderTransactionId.ShouldBe(first.ProviderTransactionId);
        terminal.StartedTransactionCount.ShouldBe(1);
    }

    /// <summary>
    /// En tehlikeli senaryo: çağıran Unknown alır, işlem sağlayıcıda ONAYLANMIŞTIR. Unknown'ı
    /// otomatik tekrar etmek burada ikinci bir tahsilat demektir - kural bu yüzden var.
    /// </summary>
    [Fact]
    public async Task Payment_ConnectionLost_Should_Return_Unknown_While_Provider_Has_Approved()
    {
        var terminal = new SimulatedPaymentTerminalAdapter(Runner(SimulatedBehavior.ConnectionLost), () => FixedNow);

        var result = await terminal.StartPaymentAsync(NewPaymentRequest("req-2"));

        result.Outcome.ShouldBe(PaymentOutcome.Unknown);
        result.IsConclusive.ShouldBeFalse();

        // Belirsizlikten çıkmanın tek güvenli yolu: sağlayıcıya sormak.
        var actual = await terminal.QueryStatusAsync("req-2");
        actual.Outcome.ShouldBe(PaymentOutcome.Approved);
        actual.IsConclusive.ShouldBeTrue();
    }

    /// <summary>Belirsiz sonuçtan sonra sorgulamak cihaza yeni işlem göndermez.</summary>
    [Fact]
    public async Task QueryStatus_Should_Not_Trigger_A_New_Transaction()
    {
        var terminal = new SimulatedPaymentTerminalAdapter(Runner(SimulatedBehavior.Timeout), () => FixedNow);

        await terminal.StartPaymentAsync(NewPaymentRequest("req-3"));
        await terminal.QueryStatusAsync("req-3");
        await terminal.QueryStatusAsync("req-3");

        terminal.StartedTransactionCount.ShouldBe(1);
    }

    [Fact]
    public async Task QueryStatus_Should_Report_NotFound_When_Transaction_Never_Reached_Provider()
    {
        var terminal = new SimulatedPaymentTerminalAdapter(Runner(SimulatedBehavior.Success), () => FixedNow);

        var result = await terminal.QueryStatusAsync("hic-gonderilmemis");

        result.Outcome.ShouldBe(PaymentOutcome.Declined);
        result.ErrorCode.ShouldBe("Payment:NotFoundAtProvider");
    }

    /// <summary>Onaylanmış işlem iptal edilemez; geri almanın yolu iadedir.</summary>
    [Fact]
    public async Task Cancel_Should_Not_Undo_An_Approved_Payment()
    {
        var terminal = new SimulatedPaymentTerminalAdapter(Runner(SimulatedBehavior.Success), () => FixedNow);
        await terminal.StartPaymentAsync(NewPaymentRequest("req-4"));

        var cancelResult = await terminal.CancelAsync("req-4");

        cancelResult.Outcome.ShouldBe(PaymentOutcome.Approved);
    }

    /// <summary>Sonuçta ham kart verisi taşınmaz; yalnızca maskeli hâl bulunur.</summary>
    [Fact]
    public async Task Payment_Result_Should_Only_Carry_Masked_Card_Data()
    {
        var terminal = new SimulatedPaymentTerminalAdapter(Runner(SimulatedBehavior.Success), () => FixedNow);

        var result = await terminal.StartPaymentAsync(NewPaymentRequest("req-5"));

        result.MaskedPan.ShouldNotBeNull();
        result.MaskedPan!.ShouldEndWith("4242");
        result.MaskedPan.ShouldStartWith("*");
    }

    /* ========================================
     * SAĞLIK YOKLAMASI
     * ======================================== */

    /// <summary>Yoklama komut çalıştırmaz: çekmeceyi açmaz, fiş bastırmaz.</summary>
    [Fact]
    public async Task Probe_Should_Not_Execute_Any_Command()
    {
        var runner = Runner(SimulatedBehavior.Success);
        var printer = new SimulatedPrinterAdapter(runner);
        var drawer = new SimulatedCashDrawerAdapter(runner);

        (await printer.ProbeAsync()).IsReady.ShouldBeTrue();
        (await drawer.ProbeAsync()).IsReady.ShouldBeTrue();

        printer.PrintedDocuments.ShouldBeEmpty();
        drawer.OpenCount.ShouldBe(0);
    }

    [Fact]
    public async Task Probe_Should_Distinguish_Unreachable_From_NotReady()
    {
        var unreachable = new SimulatedPrinterAdapter(
            new SimulatedDeviceRunner(new SimulatedDeviceOptions { IsReachable = false }, () => FixedNow));
        var notReady = new SimulatedPrinterAdapter(
            new SimulatedDeviceRunner(new SimulatedDeviceOptions { IsReachable = true, IsReady = false }, () => FixedNow));

        var unreachableHealth = await unreachable.ProbeAsync();
        var notReadyHealth = await notReady.ProbeAsync();

        unreachableHealth.IsReachable.ShouldBeFalse();
        notReadyHealth.IsReachable.ShouldBeTrue();
        notReadyHealth.IsReady.ShouldBeFalse();
    }

    /* ========================================
     * BELGE SÖZLEŞMESİ
     * ======================================== */

    /// <summary>Belge cihazdan bağımsızdır: ham byte değil, anlamlı öğeler taşır.</summary>
    [Fact]
    public async Task Printed_Document_Should_Be_Inspectable_As_Structured_Content()
    {
        var printer = new SimulatedPrinterAdapter(Runner(SimulatedBehavior.Success));

        await printer.PrintAsync(NewDocument());

        var printed = printer.PrintedDocuments[0];
        printed.Kind.ShouldBe(PrintDocumentKind.Production);
        printed.Elements.ShouldContain(e => e.Type == PrintElementType.TwoColumnText && e.Value == "Adana Kebap");
        printed.Elements.ShouldContain(e => e.Type == PrintElementType.Separator);
    }

    private static PrintDocument NewDocument()
    {
        return new PrintDocument
        {
            Kind = PrintDocumentKind.Production,
            Elements =
            {
                PrintElement.Text("MUTFAK", PrintAlignment.Center, PrintEmphasis.Bold),
                PrintElement.Separator(),
                PrintElement.TwoColumn("Adana Kebap", "2"),
                PrintElement.Feed()
            }
        };
    }

    private static PaymentRequest NewPaymentRequest(string clientRequestId)
    {
        return new PaymentRequest
        {
            ClientRequestId = clientRequestId,
            Amount = 250m,
            Currency = "TRY"
        };
    }
}
