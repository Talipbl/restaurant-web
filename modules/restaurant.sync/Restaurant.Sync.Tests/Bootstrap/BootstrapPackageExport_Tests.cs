using Restaurant.Devices.Entities;
using Restaurant.Order.Entities;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Bootstrap.Payloads;
using Shouldly;
using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// bkz. REST-319 kabul kriteri 3 - <b>başka tenant veya başka şubeye ait tek bir kayıt bile
/// pakette bulunmaz.</b>
///
/// <para>
/// Negatif izolasyon testleri kapsam matrisinin <c>Manual</c> işaretli tipleri için ZORUNLUDUR:
/// <see cref="OrderSequence"/> ne <c>IMultiTenant</c> ne <c>IMultiOrganizationUnit</c> uygular.
/// Üstelik üretim sırasında global filtreler bilerek kapalıdır, yani <c>TenantAndOu</c> tipler
/// için de kapsamın tek güvencesi exporter'daki açık <c>where</c> ifadesidir.
/// </para>
/// </summary>
public class BootstrapPackageExport_Tests : SyncIntegrationTestBase
{
    private readonly IBootstrapSectionExporter _sequenceExporter;
    private readonly IBootstrapSectionExporter _terminalExporter;
    private readonly IRepository<OrderSequence, Guid> _sequenceRepository;
    private readonly IRepository<HardwareTerminal, Guid> _terminalRepository;
    private readonly IGuidGenerator _guidGenerator;

    public BootstrapPackageExport_Tests()
    {
        var definitions = GetRequiredService<BootstrapExportDefinitions>();
        _sequenceExporter = definitions.Find("OrderSequences")!;
        _terminalExporter = definitions.Find("Terminals")!;
        _sequenceRepository = GetRequiredService<IRepository<OrderSequence, Guid>>();
        _terminalRepository = GetRequiredService<IRepository<HardwareTerminal, Guid>>();
        _guidGenerator = GetRequiredService<IGuidGenerator>();
    }

    [Fact]
    public async Task Order_sequences_must_not_leak_across_branches()
    {
        var mineOuId = Guid.NewGuid();
        var otherOuId = Guid.NewGuid();
        var terminalId = Guid.NewGuid();
        var today = DateTime.UtcNow.Date;

        await WithUnitOfWorkAsync(async () =>
        {
            await _sequenceRepository.InsertAsync(
                new OrderSequence(_guidGenerator.Create(), mineOuId, terminalId, today), autoSave: true);
            await _sequenceRepository.InsertAsync(
                new OrderSequence(_guidGenerator.Create(), otherOuId, terminalId, today), autoSave: true);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var payload = await _sequenceExporter.ExportAsync(ContextFor(mineOuId));
            var rows = RowsOf<OrderSequence>(payload.Content);

            payload.RecordCount.ShouldBe(1);
            rows.Single().Values["OrganizationUnitId"].GetGuid().ShouldBe(mineOuId);

            // Komşu şubenin kimliği içerikte HİÇ geçmemeli - tek bir alanda bile.
            Encoding.UTF8.GetString(payload.Content).ShouldNotContain(otherOuId.ToString());
        });
    }

    [Fact]
    public async Task Terminals_must_not_leak_across_branches()
    {
        var mineOuId = Guid.NewGuid();
        var otherOuId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _terminalRepository.InsertAsync(
                new HardwareTerminal(_guidGenerator.Create(), mineOuId, Guid.NewGuid(), "Kasa 1"),
                autoSave: true);
            await _terminalRepository.InsertAsync(
                new HardwareTerminal(_guidGenerator.Create(), otherOuId, Guid.NewGuid(), "Komşu Kasa"),
                autoSave: true);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var payload = await _terminalExporter.ExportAsync(ContextFor(mineOuId));

            RowsOf<HardwareTerminal>(payload.Content)
                .ShouldAllBe(x => x.Values["OrganizationUnitId"].GetGuid() == mineOuId);

            var json = Encoding.UTF8.GetString(payload.Content);
            json.ShouldNotContain(otherOuId.ToString());
            json.ShouldNotContain("Komşu Kasa");
        });
    }

    /// <summary>Boş şube hata değil, boş bölümdür: yeni açılan şubenin kutusu da kurulabilmeli.</summary>
    [Fact]
    public async Task Empty_branch_should_produce_an_empty_section()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var payload = await _sequenceExporter.ExportAsync(ContextFor(Guid.NewGuid()));

            payload.RecordCount.ShouldBe(0);
            payload.Content.Length.ShouldBeGreaterThan(0);
        });
    }

    [Fact]
    public async Task Record_count_should_match_the_serialized_content()
    {
        var ouId = Guid.NewGuid();
        var today = DateTime.UtcNow.Date;

        await WithUnitOfWorkAsync(async () =>
        {
            for (var i = 0; i < 3; i++)
            {
                await _sequenceRepository.InsertAsync(
                    new OrderSequence(_guidGenerator.Create(), ouId, Guid.NewGuid(), today), autoSave: true);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var payload = await _sequenceExporter.ExportAsync(ContextFor(ouId));

            payload.RecordCount.ShouldBe(3);
            RowsOf<OrderSequence>(payload.Content).Count.ShouldBe(3);
        });
    }

    /// <summary>
    /// Aynı veri iki kez üretildiğinde <b>aynı byte'ları</b> vermeli: chunk yeniden istendiğinde
    /// manifestteki SHA-256 özeti tutmazsa doğrulama anlamını yitirir.
    /// </summary>
    [Fact]
    public async Task Export_should_be_deterministic()
    {
        var ouId = Guid.NewGuid();
        var today = DateTime.UtcNow.Date;

        await WithUnitOfWorkAsync(async () =>
        {
            await _sequenceRepository.InsertAsync(
                new OrderSequence(_guidGenerator.Create(), ouId, Guid.NewGuid(), today), autoSave: true);
            await _sequenceRepository.InsertAsync(
                new OrderSequence(_guidGenerator.Create(), ouId, Guid.NewGuid(), today.AddDays(-1)), autoSave: true);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var first = await _sequenceExporter.ExportAsync(ContextFor(ouId));
            var second = await _sequenceExporter.ExportAsync(ContextFor(ouId));

            second.Content.ShouldBe(first.Content);
        });
    }

    /// <summary>
    /// <c>Settings</c> bölümü yalnız bu KİRACININ ve yalnız bizim modüllerin davranış anahtarlarını
    /// taşır. Kiracı ayarları arasında sır olabilir (burada e-posta parolası); başka kiracının
    /// ayarı ise doğrudan sızıntıdır (P0).
    /// </summary>
    [Fact]
    public async Task Settings_must_carry_only_this_tenants_behaviour_keys()
    {
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        var settings = GetRequiredService<IRepository<Volo.Abp.SettingManagement.Setting, Guid>>();

        await WithUnitOfWorkAsync(async () =>
        {
            await settings.InsertAsync(new Volo.Abp.SettingManagement.Setting(
                _guidGenerator.Create(), "Order.OrderNumberFormat", "X-{Sequence}", "T", tenantId.ToString()), autoSave: true);
            await settings.InsertAsync(new Volo.Abp.SettingManagement.Setting(
                _guidGenerator.Create(), "Abp.Mailing.Smtp.Password", "gizli-parola", "T", tenantId.ToString()), autoSave: true);
            await settings.InsertAsync(new Volo.Abp.SettingManagement.Setting(
                _guidGenerator.Create(), "Order.OrderNumberFormat", "BASKA-KIRACI", "T", otherTenantId.ToString()), autoSave: true);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var exporter = GetRequiredService<BootstrapExportDefinitions>().Find("Settings")!;
            var payload = await exporter.ExportAsync(
                new BootstrapExportContext(Guid.NewGuid(), Guid.NewGuid(), tenantId, Guid.NewGuid(), DateTime.UtcNow, null));

            payload.RecordCount.ShouldBe(1);

            var json = Encoding.UTF8.GetString(payload.Content);
            json.ShouldContain("X-{Sequence}");
            json.ShouldNotContain("gizli-parola");
            json.ShouldNotContain("BASKA-KIRACI");
        });
    }

    private static BootstrapExportContext ContextFor(Guid organizationUnitId) =>
        new(Guid.NewGuid(), Guid.NewGuid(), null, organizationUnitId, DateTime.UtcNow, null);

    private static System.Collections.Generic.List<BootstrapRow> RowsOf<T>(byte[] content) =>
        JsonSerializer.Deserialize<BootstrapSectionContent>(content, BootstrapJson.Options)!
            .Entities[typeof(T).FullName!];
}
