using System;
using System.Collections.Generic;
using System.Linq;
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
    public void Satir_eslemesi_koleksiyon_sirasina_degil_kalici_kimlige_bakmali()
    {
        var source = Json("""{"lines":[{"id":5,"quantity":2},{"id":6,"quantity":3}]}""");
        var cloud = Json("""{"lines":[{"id":90,"quantity":3},{"id":80,"quantity":2}]}""");
        var map = SyncReplayRegistry.ValidateResult(source, cloud, new Dictionary<int,int> { [5] = 80, [6] = 90 });
        map[5].ShouldBe(80);
        map[6].ShouldBe(90);
    }

    [Fact]
    public void Bulut_fiyati_degismisse_sessiz_yeniden_fiyatlama_yapilmamali()
    {
        Should.Throw<BusinessException>(() => SyncReplayRegistry.ValidateResult(
            Json("""{"lines":[{"id":1,"unitPrice":10}]}"""),
            Json("""{"lines":[{"id":99,"unitPrice":11}]}"""), new()))
            .Code.ShouldBe(SyncErrorCodes.ReplayResultMismatch);
    }

    [Fact]
    public void Kasa_kapanis_girdileri_bulutta_farkli_hesaplanirsa_sessizce_kabul_edilmemeli()
    {
        var box = Json("""{"expectedCash":155,"difference":-5,"paymentBreakdown":{"cashAmount":40,"cardAmount":60,"mealCardAmount":0,"otherAmount":0,"cashTipTotal":5,"cashInMovementsTotal":10,"cashOutMovementsTotal":0,"tipsCountTowardCash":true}}""");
        var cloud = Json("""{"expectedCash":150,"difference":0,"paymentBreakdown":{"cashAmount":40,"cardAmount":60,"mealCardAmount":0,"otherAmount":0,"cashTipTotal":5,"cashInMovementsTotal":10,"cashOutMovementsTotal":0,"tipsCountTowardCash":false}}""");

        var exception = Should.Throw<BusinessException>(() =>
            SyncReplayRegistry.ValidateResult(box, cloud, new()));

        exception.Code.ShouldBe(SyncErrorCodes.ReplayResultMismatch);
    }

    [Fact]
    public void Ayni_zaman_veritabani_kind_bilgisini_kaybetse_de_eslesmeli()
    {
        var source = Json("""{"creationTime":"2026-09-06T01:02:03.1234567Z"}""");
        var cloud = Json("""{"creationTime":"2026-09-06T01:02:03.1234567"}""");

        Should.NotThrow(() => SyncReplayRegistry.ValidateResult(source, cloud, new()));
    }

    // bkz. REST-343 - kutu ödeme zamanını Kind=Local (saat dilimi ekiyle), bulut zarftaki
    // OccurredAt'ten eksiz yazar. Aynı an; ödemeler alan alan ve tarih toleransıyla karşılaştırılmalı.
    [Fact]
    public void Odeme_zamani_saat_dilimi_ekiyle_gelse_de_eslesmeli()
    {
        var box = Json("""{"payments":[{"id":"5c82ddd4-550e-482d-b674-58d6a0f76313","type":2,"amount":289.9,"tip":0.0000,"paidAt":"2026-10-03T19:07:37.5252217+03:00","receivedByUserId":"71265e6a-00c8-bebd-c65d-3a23278a9385","cashSessionId":"fceef669-8fc2-e041-34c6-3a241485708b"}]}""");
        var cloud = Json("""{"payments":[{"id":"5c82ddd4-550e-482d-b674-58d6a0f76313","type":2,"amount":289.9,"tip":0.0000,"paidAt":"2026-10-03T19:07:37.5252217","receivedByUserId":"71265e6a-00c8-bebd-c65d-3a23278a9385","cashSessionId":"fceef669-8fc2-e041-34c6-3a241485708b"}]}""");

        Should.NotThrow(() => SyncReplayRegistry.ValidateResult(box, cloud, new()));
    }

    // Saat dilimi eki makinenin saat dilimine ÇEVRİLMEZ: bulut UTC'de çalışsa da aynı duvar saati eşleşir.
    [Fact]
    public void Tarih_karsilastirmasi_makinenin_saat_dilimine_bagli_olmamali()
    {
        var source = Json("""{"openedAt":"2026-10-03T19:07:37.5252217+03:00"}""");
        var cloud = Json("""{"openedAt":"2026-10-03T19:07:37.5252217"}""");

        Should.NotThrow(() => SyncReplayRegistry.ValidateResult(source, cloud, new()));
        Should.Throw<BusinessException>(() => SyncReplayRegistry.ValidateResult(
                source, Json("""{"openedAt":"2026-10-03T16:07:37.5252217"}"""), new()))
            .Code.ShouldBe(SyncErrorCodes.ReplayResultMismatch);
    }

    [Theory]
    [InlineData("amount", "289.8")]
    [InlineData("type", "1")]
    [InlineData("tip", "1")]
    [InlineData("receivedByUserId", "\"00000000-0000-0000-0000-000000000001\"")]
    [InlineData("cashSessionId", "\"00000000-0000-0000-0000-000000000002\"")]
    [InlineData("paidAt", "\"2026-10-03T19:08:37.5252217\"")]
    public void Odeme_alani_farkliysa_uyusmazlik_vermeli(string field, string cloudValue)
    {
        var fields = new Dictionary<string, string>
        {
            ["id"] = "\"5c82ddd4-550e-482d-b674-58d6a0f76313\"", ["type"] = "2", ["amount"] = "289.9", ["tip"] = "0",
            ["paidAt"] = "\"2026-10-03T19:07:37.5252217+03:00\"",
            ["receivedByUserId"] = "\"71265e6a-00c8-bebd-c65d-3a23278a9385\"",
            ["cashSessionId"] = "\"fceef669-8fc2-e041-34c6-3a241485708b\""
        };
        string Payment(Dictionary<string, string> f) =>
            "{\"payments\":[{" + string.Join(",", f.Select(kv => $"\"{kv.Key}\":{kv.Value}")) + "}]}";
        var cloudFields = new Dictionary<string, string>(fields) { [field] = cloudValue };

        Should.Throw<BusinessException>(() => SyncReplayRegistry.ValidateResult(
                Json(Payment(fields)), Json(Payment(cloudFields)), new()))
            .Code.ShouldBe(SyncErrorCodes.ReplayResultMismatch);
    }

    [Fact]
    public void Uygulanmis_inbox_sonradan_hata_veya_baska_sonuc_yapilamamali()
    {
        var inbox = new SyncCommandInbox(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), 1, new string('A',64), "{}", DateTime.UtcNow);
        inbox.Complete("{}", "{}", DateTime.UtcNow);
        Should.Throw<InvalidOperationException>(() => inbox.Fail("Hata", DateTime.UtcNow));
        Should.Throw<InvalidOperationException>(() => inbox.Complete("{}", "{}", DateTime.UtcNow));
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
