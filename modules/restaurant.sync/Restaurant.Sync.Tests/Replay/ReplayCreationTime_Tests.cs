using System;
using Restaurant.Shared.Sync;
using Shouldly;
using Volo.Abp.Auditing;
using Xunit;

namespace Restaurant.Sync.Tests.Replay;

/// <summary>
/// Komut sonucu <c>creationTime</c> taşır ve bulut replay'i onu tick eşitliğiyle karşılaştırır.
/// Oluşturma zamanı "kaydın eklendiği an" olursa alt kayıt oluşturan her komut (CreateGoodsReceipt)
/// kalıcı ResultMismatch alır; iki taraf da operasyon zamanını yazmalı.
/// </summary>
public class ReplayCreationTime_Tests : SyncIntegrationTestBase
{
    [Fact]
    public void Senkron_komutu_kapsaminda_olusturma_zamani_operasyon_zamani_olmali()
    {
        var operationTime = new DateTime(2026, 9, 26, 13, 38, 21, DateTimeKind.Local).AddTicks(7079034);
        var entity = new CreationTimeProbe();

        using (ReplayContext.CaptureTime(operationTime))
        {
            GetRequiredService<IAuditPropertySetter>().SetCreationProperties(entity);
        }

        entity.CreationTime.Ticks.ShouldBe(operationTime.Ticks);
    }

    [Fact]
    public void Senkron_komutu_disinda_olusturma_zamani_saatten_gelmeli()
    {
        var entity = new CreationTimeProbe();

        GetRequiredService<IAuditPropertySetter>().SetCreationProperties(entity);

        entity.CreationTime.ShouldNotBe(default);
        entity.CreationTime.Year.ShouldBeGreaterThan(2000);
    }

    private sealed class CreationTimeProbe : IHasCreationTime
    {
        public DateTime CreationTime { get; set; }
    }
}
