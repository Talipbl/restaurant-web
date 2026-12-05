using Restaurant.Devices.Entities;
using Restaurant.Devices.Services;
using Restaurant.Order.Entities;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Shouldly;
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.BlobStoring;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Paket üretim motorunun uçtan uca davranışı: cutover kilidi, manifest,
/// özet ve chunk'lar.
/// </summary>
public class BranchBootstrapPackageBuilder_Tests : SyncIntegrationTestBase
{
    private readonly BranchBootstrapPackageBuilder _builder;
    private readonly BranchBoxManager _boxManager;
    private readonly BranchOperationStateManager _branchOperationStateManager;
    private readonly BusinessDayManager _businessDayManager;
    private readonly IRepository<BranchBootstrapPackage, Guid> _packageRepository;
    private readonly IRepository<OrderSequence, Guid> _sequenceRepository;
    private readonly IBlobContainer<BootstrapPackageContainer> _blobContainer;
    private readonly IGuidGenerator _guidGenerator;
    private readonly ICurrentTenant _currentTenant;

    public BranchBootstrapPackageBuilder_Tests()
    {
        _builder = GetRequiredService<BranchBootstrapPackageBuilder>();
        _boxManager = GetRequiredService<BranchBoxManager>();
        _branchOperationStateManager = GetRequiredService<BranchOperationStateManager>();
        _businessDayManager = GetRequiredService<BusinessDayManager>();
        _packageRepository = GetRequiredService<IRepository<BranchBootstrapPackage, Guid>>();
        _sequenceRepository = GetRequiredService<IRepository<OrderSequence, Guid>>();
        _blobContainer = GetRequiredService<IBlobContainer<BootstrapPackageContainer>>();
        _guidGenerator = GetRequiredService<IGuidGenerator>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    [Fact]
    public async Task Build_should_produce_a_ready_package_with_verifiable_sections()
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);

        await WithUnitOfWorkAsync(() => _sequenceRepository.InsertAsync(
            new OrderSequence(_guidGenerator.Create(), ouId, Guid.NewGuid(), DateTime.UtcNow.Date),
            autoSave: true));

        Guid packageId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var package = await _builder.BuildAsync(boxId);
            packageId = package.Id;

            package.Status.ShouldBe(BootstrapPackageStatus.Ready);
            package.BranchBoxId.ShouldBe(boxId);
            package.OrganizationUnitId.ShouldBe(ouId);
            package.ProtocolVersion.ShouldBe(BootstrapProtocol.Version);
            BootstrapManifestMapper.Map(package).MinReaderProtocolVersion.ShouldBe(BootstrapProtocol.MinReaderVersion);
            package.FinalWatermark.ShouldNotBeNull();

            // İki referans bölüm; bütün bölümlerin kapsamı BootstrapSectionRegistry_Tests'te sınanır.
            package.Sections.ShouldContain(x => x.Name == "OrderSequences");
            package.Sections.ShouldContain(x => x.Name == "Terminals");
        });

        // Manifestteki özet, blob'daki gerçek içerikle tutmalı: doğrulamanın tek dayanağı bu.
        await WithUnitOfWorkAsync(async () =>
        {
            var package = await _packageRepository.GetAsync(packageId);
            var section = package.Sections.Single(x => x.Name == "OrderSequences");

            section.RecordCount.ShouldBe(1);
            section.ChunkCount.ShouldBe(1);

            var chunk = await _blobContainer.GetAllBytesAsync(
                BranchBootstrapPackageBuilder.BlobNameFor(package.Id, section.Name, 0));

            chunk.Length.ShouldBe((int)section.ByteSize);
            Convert.ToBase64String(SHA256.HashData(chunk)).ShouldBe(section.Sha256);
        });
    }

    /// <summary>
    /// Kabul kriteri 5: açık iş günü varken geçiş reddedilir. Kilit KONMADAN reddedilmeli —
    /// aksi hâlde şube gereksiz yere kapatılıp bırakılırdı.
    /// </summary>
    [Fact]
    public async Task Open_business_day_should_block_the_build_without_locking_the_branch()
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);

        using (AsCloudWrite())
        {
            await WithUnitOfWorkAsync(() =>
                _businessDayManager.OpenDayAsync(ouId, Guid.NewGuid(), DateTime.UtcNow));
        }

        await WithUnitOfWorkAsync(async () =>
            (await Should.ThrowAsync<BusinessException>(() => _builder.BuildAsync(boxId)))
                .Code.ShouldBe(SyncErrorCodes.BootstrapCutoverPreconditionsFailed));

        await WithUnitOfWorkAsync(async () =>
            (await _branchOperationStateManager.IsCutoverLockedAsync(ouId)).ShouldBeFalse());
    }

    /// <summary>Başarılı üretim şube yazmalarını kapatır; geçiş penceresi burada başlar.</summary>
    [Fact]
    public async Task Successful_build_should_lock_the_branch_for_cutover()
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);

        await WithUnitOfWorkAsync(() => _builder.BuildAsync(boxId));

        await WithUnitOfWorkAsync(async () =>
            (await _branchOperationStateManager.IsCutoverLockedAsync(ouId)).ShouldBeTrue());
    }

    /// <summary>
    /// Yeniden üretim: kilit aynı kutu için idempotent olduğundan ikinci tur geçer ve önceki
    /// paket <c>Expired</c> olur — iki paket aynı anda indirilebilir durumda kalamaz.
    /// </summary>
    [Fact]
    public async Task Rebuilding_should_expire_the_previous_package()
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);

        Guid firstId = default;
        await WithUnitOfWorkAsync(async () => firstId = (await _builder.BuildAsync(boxId)).Id);

        Guid secondId = default;
        await WithUnitOfWorkAsync(async () => secondId = (await _builder.BuildAsync(boxId)).Id);

        await WithUnitOfWorkAsync(async () =>
        {
            secondId.ShouldNotBe(firstId);

            (await _packageRepository.GetAsync(firstId)).Status.ShouldBe(BootstrapPackageStatus.Expired);
            (await _packageRepository.GetAsync(secondId)).Status.ShouldBe(BootstrapPackageStatus.Ready);

            var downloadable = (await _packageRepository.GetListAsync(x => x.BranchBoxId == boxId))
                .Count(x => x.IsDownloadable(DateTime.UtcNow));

            downloadable.ShouldBe(1);
        });
    }

    /// <summary>
    /// Kabul kriteri 3'ün paket seviyesindeki karşılığı: paket KENDİ şubesinin kimliğini taşır
    /// ve başka şubenin verisi bölümlere girmez.
    /// </summary>
    [Fact]
    public async Task Package_must_not_contain_another_branch_data()
    {
        var mineOuId = Guid.NewGuid();
        var otherOuId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(mineOuId);

        await WithUnitOfWorkAsync(() => _sequenceRepository.InsertAsync(
            new OrderSequence(_guidGenerator.Create(), otherOuId, Guid.NewGuid(), DateTime.UtcNow.Date),
            autoSave: true));

        Guid packageId = default;
        await WithUnitOfWorkAsync(async () => packageId = (await _builder.BuildAsync(boxId)).Id);

        await WithUnitOfWorkAsync(async () =>
        {
            var package = await _packageRepository.GetAsync(packageId);
            var section = package.Sections.Single(x => x.Name == "OrderSequences");

            // Komşu şubenin tek sayacı vardı; bizim bölümümüz BOŞ olmalı.
            section.RecordCount.ShouldBe(0);
        });
    }

    [Fact]
    public async Task Build_should_work_when_box_belongs_to_tenant_and_caller_is_host()
    {
        var tenantId = Guid.NewGuid();
        var ouId = Guid.NewGuid();
        Guid boxId = default;

        using (_currentTenant.Change(tenantId))
        {
            boxId = await CreateEnrolledBoxAsync(ouId);
        }

        // Host bağlamında (CurrentTenant.Id == null) iken BuildAsync çağrılır
        await WithUnitOfWorkAsync(async () =>
        {
            _currentTenant.Id.ShouldBeNull();
            var package = await _builder.BuildAsync(boxId);
            package.Status.ShouldBe(BootstrapPackageStatus.Ready);
            package.BranchBoxId.ShouldBe(boxId);
            package.TenantId.ShouldBe(tenantId);
        });
    }

    private async Task<Guid> CreateEnrolledBoxAsync(Guid organizationUnitId)
    {
        Guid boxId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _boxManager.CreateAsync(organizationUnitId, "Kutu");
            var token = await _boxManager.IssueEnrollmentTokenAsync(box.Id);
            await _boxManager.EnrollAsync(box.Id, token);
            boxId = box.Id;
        });

        // Paket üretimi kiracı onayı olmadan çalışmaz.
        await ApproveCutoverAsync(organizationUnitId, boxId);

        return boxId;
    }
}
