using Restaurant.Order.Entities;
using Restaurant.Shared.Onboarding;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Entities;
using Shouldly;
using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// bkz. REST-319 - satır serileştiricisinin round-trip regresyon testleri.
///
/// <para>
/// Bu dosya bir hatanın mezar taşıdır: Faz 4'te entity'ler System.Text.Json ile CLR property
/// üzerinden taşınıyordu ve <c>private set</c> alanlar SESSİZCE düşüyordu —
/// <c>OrderSequence.LastNumber</c> 3 olarak gidip 0 olarak geliyor, kutu sipariş numarasını
/// baştan üretip buluttakilerle çakışıyordu. Testler yakalamadı çünkü sayaçlar hep 0'dı.
/// Buradaki testler tam olarak sıfır olmayan, private setter'lı durumu ölçüyor.
/// </para>
/// </summary>
public class BootstrapSerializationProbe_Tests : SyncIntegrationTestBase
{
    [Fact]
    public async Task Private_setter_state_should_survive_the_row_round_trip()
    {
        var sequence = new OrderSequence(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow.Date);
        sequence.GetNext();
        sequence.GetNext();
        sequence.GetNext();

        await WithUnitOfWorkAsync(async () =>
        {
            var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(OrderSequence));
            var wire = OverTheWire(BootstrapRowSerializer.ToRow(dbContext.Entry(sequence)));

            BootstrapRowSerializer.Insert(dbContext, dbContext.Model.FindEntityType(typeof(OrderSequence))!, wire);
            await dbContext.SaveChangesAsync();
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var stored = await GetRequiredService<IRepository<OrderSequence, Guid>>().GetAsync(sequence.Id);

            stored.LastNumber.ShouldBe(3);
            stored.OrganizationUnitId.ShouldBe(sequence.OrganizationUnitId);
        });
    }

    /// <summary>
    /// Owned koleksiyon ve owned tipin kendi private setter'ları: checkpoint'lerin indirme ve
    /// uygulama ilerlemesi gidip gelmeli, sahiplik yabancı anahtarı EF tarafından kurulmalı.
    /// </summary>
    [Fact]
    public async Task Owned_collection_should_survive_the_row_round_trip()
    {
        var run = NewRun(Guid.NewGuid());
        var applied = run.GetOrAddCheckpoint("A");
        applied.RecordDownloadedChunk(2);
        applied.MarkApplied(7, DateTime.UtcNow);
        run.GetOrAddCheckpoint("B");

        await WithUnitOfWorkAsync(async () =>
        {
            var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(BootstrapRun));
            var wire = OverTheWire(BootstrapRowSerializer.ToRow(dbContext.Entry(run)));

            BootstrapRowSerializer.Insert(dbContext, dbContext.Model.FindEntityType(typeof(BootstrapRun))!, wire);
            await dbContext.SaveChangesAsync();
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var stored = await GetRequiredService<IRepository<BootstrapRun, Guid>>().GetAsync(run.Id);

            stored.Checkpoints.Count.ShouldBe(2);

            var a = stored.Checkpoints.Single(x => x.SectionName == "A");
            a.DownloadedChunkCount.ShouldBe(3);
            a.IsApplied.ShouldBeTrue();
            a.AppliedRecordCount.ShouldBe(7);
        });
    }

    /// <summary>
    /// Mevcut satır güncellenirken owned koleksiyon birleştirilmez, BÜTÜN olarak yenilenir —
    /// katalog kanalıyla aynı kural (ADR 2026-09-05). Aynı paketin ikinci uygulaması mükerrer
    /// çocuk satırı doğurmamalı.
    /// </summary>
    [Fact]
    public async Task Update_should_replace_the_owned_collection()
    {
        var runId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var original = NewRun(runId);
            original.GetOrAddCheckpoint("A");
            original.GetOrAddCheckpoint("B");

            await GetRequiredService<IRepository<BootstrapRun, Guid>>().InsertAsync(original, autoSave: true);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var replacement = NewRun(runId);
            replacement.GetOrAddCheckpoint("C");

            var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(BootstrapRun));
            var wire = OverTheWire(BootstrapRowSerializer.ToRow(dbContext.Entry(replacement)));

            var existing = dbContext.Find(typeof(BootstrapRun), runId)!;
            BootstrapRowSerializer.Update(dbContext, dbContext.Entry(existing), wire);
            await dbContext.SaveChangesAsync();
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var stored = await GetRequiredService<IRepository<BootstrapRun, Guid>>().GetAsync(runId);

            stored.Checkpoints.Select(x => x.SectionName).ShouldBe(new[] { "C" });
        });
    }

    /// <summary>
    /// bkz. REST-320 - <b>owned TEKİL referans</b> (table splitting): <c>TenantProfile</c>'ın iki
    /// adresi sahibiyle AYNI satıra, önekli sütunlara yazılır.
    ///
    /// <para>
    /// Gerçek SQL Server koşusunda aktarım tam burada duruyordu: kök satırın INSERT'i adres
    /// sütunlarını hiç içermiyor, owned entry ayrı bir <c>Added</c> komuta düşüyor ve
    /// <c>AbpDbConcurrencyException</c> ("expected 1 row, actually 0") ile grup transaction'ı
    /// geri alınıyordu. Belirti yanıltıcıydı: hata eşzamanlılık gibi görünüyor, oysa aynı satıra
    /// iki kez yazma denemesi.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Owned_reference_sharing_the_owner_table_should_survive_the_row_round_trip()
    {
        var profileId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();

        var profile = new TenantProfile(profileId, tenantId);
        profile.SetBilling(
            "fatura@ornek.test",
            new Address("TR", "İstanbul", "Kadıköy", "Bağdat Cad. 1", "34710"),
            isEInvoiceTaxpayer: true);

        await WithUnitOfWorkAsync(async () =>
        {
            var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(TenantProfile));
            var wire = OverTheWire(BootstrapRowSerializer.ToRow(dbContext.Entry(profile)));

            BootstrapRowSerializer.Insert(dbContext, dbContext.Model.FindEntityType(typeof(TenantProfile))!, wire);
            await dbContext.SaveChangesAsync();
        });

        // Profil kiracıya ait: okuma da kiracı bağlamında yapılır, yoksa satırı kiracı filtresi
        // gizler (kutuda bu bağlamı bootstrap orkestratörü kuruyor).
        using (GetRequiredService<ICurrentTenant>().Change(tenantId))
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var stored = await GetRequiredService<IRepository<TenantProfile, Guid>>().GetAsync(profileId);

                stored.BillingAddress.City.ShouldBe("İstanbul");
                stored.BillingAddress.PostalCode.ShouldBe("34710");
                stored.IsEInvoiceTaxpayer.ShouldBeTrue();
            });
        }
    }

    private static BootstrapRun NewRun(Guid id) =>
        new(id, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BootstrapProtocolVersion, "unknown", DateTime.UtcNow);

    private const int BootstrapProtocolVersion = 1;

    /// <summary>Satırı gerçekten tel üzerinden geçmiş gibi JSON'a yazıp geri okur.</summary>
    private static BootstrapRow OverTheWire(BootstrapRow row) =>
        JsonSerializer.Deserialize<BootstrapRow>(
            JsonSerializer.SerializeToUtf8Bytes(row, BootstrapJson.Options), BootstrapJson.Options)!;
}
