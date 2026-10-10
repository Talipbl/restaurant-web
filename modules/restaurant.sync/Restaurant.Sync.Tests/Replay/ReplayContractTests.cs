using System;
using System.Text.Json;
using System.Threading.Tasks;
using Restaurant.Shared.Sync;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Replay;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Restaurant.Sync.Tests.Replay;

public class ReplayContractTests
{
    [Fact]
    public async Task Replay_baglami_ic_ice_ve_paralel_akislardan_sizmamali()
    {
        var context = new ReplayContext();
        var first = new ReplayOperation(Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow.AddHours(-8), Json("{}"));
        using (context.Change(first))
        {
            await Task.Run(() =>
            {
                using (context.Change(first with { CommandId = Guid.NewGuid() }))
                    context.Current!.CommandId.ShouldNotBe(first.CommandId);
                context.Current.ShouldBe(first);
            });
            context.Current.ShouldBe(first);
        }
        context.Current.ShouldBeNull();
    }

    [Theory]
    [InlineData("DeleteTenant", "Order", 2)]
    [InlineData("CreateOrder", "Order", 1)]
    [InlineData("CreateOrder", "CashSession", 2)]
    public void Kayitli_olmayan_cagri_ve_surum_calistirilmamali(string name, string aggregate, int version)
    {
        var registry = new SyncReplayRegistry();
        Should.Throw<BusinessException>(() => registry.Resolve(new SubmitSyncCommandDto
            { CommandName = name, AggregateType = aggregate, PayloadVersion = version }))
            .Code.ShouldBe(SyncErrorCodes.ReplayUnsupportedCommand);
    }

    [Fact]
    public void Kasa_kapanis_girdileri_bulutta_farkli_hesaplanirsa_sessizce_kabul_edilmemeli()
    {
        var box = Json("""{"expectedCash":155,"difference":-5,"paymentBreakdown":{"cashAmount":40,"cardAmount":60,"mealCardAmount":0,"otherAmount":0,"cashTipTotal":5,"cashInMovementsTotal":10,"cashOutMovementsTotal":0,"tipsCountTowardCash":true}}""");
        var cloud = Json("""{"expectedCash":150,"difference":0,"paymentBreakdown":{"cashAmount":40,"cardAmount":60,"mealCardAmount":0,"otherAmount":0,"cashTipTotal":5,"cashInMovementsTotal":10,"cashOutMovementsTotal":0,"tipsCountTowardCash":false}}""");

        var exception = Should.Throw<BusinessException>(() =>
            SyncReplayRegistry.ValidateResult(box, cloud));

        exception.Code.ShouldBe(SyncErrorCodes.ReplayResultMismatch);
    }

    [Fact]
    public void Ayni_zaman_veritabani_kind_bilgisini_kaybetse_de_eslesmeli()
    {
        var source = Json("""{"creationTime":"2026-09-06T01:02:03.1234567Z"}""");
        var cloud = Json("""{"creationTime":"2026-09-06T01:02:03.1234567"}""");

        Should.NotThrow(() => SyncReplayRegistry.ValidateResult(source, cloud));
    }

    // Saat dilimi eki makinenin saat dilimine ÇEVRİLMEZ: bulut UTC'de çalışsa da aynı duvar saati eşleşir.
    [Fact]
    public void Tarih_karsilastirmasi_makinenin_saat_dilimine_bagli_olmamali()
    {
        var source = Json("""{"openedAt":"2026-10-03T19:07:37.5252217+03:00"}""");
        var cloud = Json("""{"openedAt":"2026-10-03T19:07:37.5252217"}""");

        Should.NotThrow(() => SyncReplayRegistry.ValidateResult(source, cloud));
        Should.Throw<BusinessException>(() => SyncReplayRegistry.ValidateResult(
                source, Json("""{"openedAt":"2026-10-03T16:07:37.5252217"}""")))
            .Code.ShouldBe(SyncErrorCodes.ReplayResultMismatch);
    }

    [Fact]
    public void Uygulanmis_inbox_sonradan_hata_veya_baska_sonuc_yapilamamali()
    {
        var inbox = new SyncCommandInbox(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), 1, new string('A',64), "{}", DateTime.UtcNow);
        inbox.Complete("{}", DateTime.UtcNow);
        Should.Throw<InvalidOperationException>(() => inbox.Fail("Hata", DateTime.UtcNow));
        Should.Throw<InvalidOperationException>(() => inbox.Complete("{}", DateTime.UtcNow));
    }

    [Fact]
    public void Inbox_kutu_zamaniyla_buluta_varis_zamanini_ayri_tutmali()
    {
        var cloudReceivedAt = new DateTime(2026, 9, 6, 12, 30, 0, DateTimeKind.Utc);
        var inbox = new SyncCommandInbox(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), 1, new string('A', 64), "{}", cloudReceivedAt,
            "{\"occurredAt\":\"2026-09-01T22:00:00Z\"}");

        inbox.CloudReceivedAt.ShouldBe(cloudReceivedAt);
        inbox.EnvelopeJson.ShouldContain("2026-09-01T22:00:00Z");
    }

    private static JsonElement Json(string value) => JsonSerializer.Deserialize<JsonElement>(value);
}
