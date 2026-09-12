using Restaurant.Devices.Services;
using Restaurant.Shared.Data;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Entities;
using Shouldly;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// bkz. REST-322 - cutover onayının yaşam döngüsü: <c>Approve → Bind → Consume</c>, yan dal
/// <c>Revoke</c>.
///
/// <para>
/// Korunan asıl karar, sürenin <b>yalnız yeni geçiş başlatmayı</b> sınırlamasıdır. Pakete
/// bağlanmış bir onayın süresi dolduğunda tüketimi de reddedilseydi, kilitli şube + süresi
/// dolmuş onay yalnız acil müdahaleyle çıkılan bir kilitlenme olurdu — yani onay mekanizması
/// tam da korumaya çalıştığı dükkânı kilitlerdi.
/// </para>
/// </summary>
public class CutoverAuthorization_Tests : SyncIntegrationTestBase
{
    private readonly CutoverAuthorizationManager _manager;
    private readonly BranchBoxManager _boxManager;
    private readonly BranchBootstrapPackageBuilder _builder;
    private readonly IRepository<BranchBoxCutoverAuthorization, Guid> _repository;
    private readonly IOrganizationUnitScopeProvider _ouScope;

    public CutoverAuthorization_Tests()
    {
        _manager = GetRequiredService<CutoverAuthorizationManager>();
        _boxManager = GetRequiredService<BranchBoxManager>();
        _builder = GetRequiredService<BranchBootstrapPackageBuilder>();
        _repository = GetRequiredService<IRepository<BranchBoxCutoverAuthorization, Guid>>();
        _ouScope = GetRequiredService<IOrganizationUnitScopeProvider>();
    }

    /* ========================================
     * ONAYIN KAPSAMI
     * ======================================== */

    /// <summary>Kabul kriteri 2: şube müdürü başka şubeye onay veremez.</summary>
    [Fact]
    public async Task Approval_should_be_rejected_for_an_inaccessible_branch()
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);

        await WithUnitOfWorkAsync(async () =>
        {
            // Onaylayanın erişebildiği şube BAŞKA bir şube.
            _ouScope.CommitAccessibleOrganizationUnitIds(new[] { Guid.NewGuid() });

            var exception = await Should.ThrowAsync<BusinessException>(
                () => _manager.ApproveAsync(ouId, boxId, Guid.NewGuid()));

            exception.Code.ShouldBe(SyncErrorCodes.CutoverAuthorizationBranchNotAccessible);
        });
    }

    /// <summary>Kabul kriteri 3: onay başka şube veya kutu için kullanılamaz.</summary>
    [Fact]
    public async Task Authorization_should_not_serve_another_branch_or_box()
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);

        var authorization = await ApproveCutoverAsync(ouId, boxId);

        await WithUnitOfWorkAsync(async () =>
        {
            var stored = await _repository.GetAsync(authorization.Id);

            Should.Throw<BusinessException>(() => stored.EnsureBelongsTo(Guid.NewGuid(), boxId))
                .Code.ShouldBe(SyncErrorCodes.CutoverAuthorizationScopeMismatch);

            Should.Throw<BusinessException>(() => stored.EnsureBelongsTo(ouId, Guid.NewGuid()))
                .Code.ShouldBe(SyncErrorCodes.CutoverAuthorizationScopeMismatch);
        });
    }

    /// <summary>Bir kutu için tek açık onay; ikincisi hangi onayın tüketileceğini belirsiz kılardı.</summary>
    [Fact]
    public async Task Second_open_approval_should_be_rejected()
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);

        await ApproveCutoverAsync(ouId, boxId);

        await WithUnitOfWorkAsync(async () =>
        {
            _ouScope.CommitAccessibleOrganizationUnitIds(new[] { ouId });

            var exception = await Should.ThrowAsync<BusinessException>(
                () => _manager.ApproveAsync(ouId, boxId, Guid.NewGuid()));

            exception.Code.ShouldBe(SyncErrorCodes.CutoverAuthorizationAlreadyOpen);
        });
    }

    /* ========================================
     * PAKET ÜRETİMİ ve TÜKETİM
     * ======================================== */

    /// <summary>Kabul kriteri 4: host onaysız paket üretemez.</summary>
    [Fact]
    public async Task Prepare_without_an_approval_should_be_rejected()
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Should.ThrowAsync<BusinessException>(() => _builder.BuildAsync(boxId));

            exception.Code.ShouldBe(SyncErrorCodes.CutoverAuthorizationMissing);
        });
    }

    /// <summary>Kabul kriteri 7: teknik yeniden deneme AYNI onayı yeniden bağlar.</summary>
    [Fact]
    public async Task Rebuilding_should_rebind_the_same_approval()
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);

        var authorization = await ApproveCutoverAsync(ouId, boxId);

        Guid firstPackageId = default;
        Guid secondPackageId = default;

        await WithUnitOfWorkAsync(async () => firstPackageId = (await _builder.BuildAsync(boxId)).Id);
        await WithUnitOfWorkAsync(async () => secondPackageId = (await _builder.BuildAsync(boxId)).Id);

        firstPackageId.ShouldNotBe(secondPackageId);

        await WithUnitOfWorkAsync(async () =>
        {
            var stored = await _repository.GetAsync(authorization.Id);

            // Kiracıdan yeni onay İSTENMEDİ; aynı kayıt yeni pakete bağlandı.
            stored.Id.ShouldBe(authorization.Id);
            stored.BoundPackageId.ShouldBe(secondPackageId);
            stored.IsOpen.ShouldBeTrue();
        });
    }

    /// <summary>Kabul kriteri 5: geri alınmış onayla paket üretilemez.</summary>
    [Fact]
    public async Task Prepare_with_a_revoked_approval_should_be_rejected()
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);

        var authorization = await ApproveCutoverAsync(ouId, boxId);

        await WithUnitOfWorkAsync(async () =>
        {
            _ouScope.CommitAccessibleOrganizationUnitIds(new[] { ouId });
            await _manager.RevokeAsync(authorization.Id, "kiracı vazgeçti");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Should.ThrowAsync<BusinessException>(() => _builder.BuildAsync(boxId));

            // Geri alınmış onay AÇIK onay sayılmaz, yani ortada onay yoktur.
            exception.Code.ShouldBe(SyncErrorCodes.CutoverAuthorizationMissing);
        });
    }

    /// <summary>
    /// Kabul kriteri 5'in ikinci yarısı: <b>pakete bağlı onay süresi dolsa da tüketilebilir.</b>
    /// Bu davranış olmasaydı, kilitli şube + süresi dolmuş onay yalnız acil müdahaleyle
    /// çıkılan bir kilitlenme olurdu.
    /// </summary>
    [Fact]
    public async Task Bound_approval_should_be_consumable_after_it_expires()
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);

        var authorization = await ApproveCutoverAsync(ouId, boxId);

        Guid packageId = default;
        await WithUnitOfWorkAsync(async () => packageId = (await _builder.BuildAsync(boxId)).Id);

        await WithUnitOfWorkAsync(async () =>
        {
            var stored = await _repository.GetAsync(authorization.Id);

            // Süre dolmuş sayılsın diye tüketimi GELECEKTEKİ bir anla değil, entity'nin kendi
            // kuralıyla sınıyoruz: Consume, ExpiresAt'e BAKMAZ.
            stored.Consume(packageId, stored.ExpiresAt.AddDays(7));

            stored.ConsumedAt.ShouldNotBeNull();
            stored.IsOpen.ShouldBeFalse();
        });
    }

    /// <summary>Tüketilen onay bir daha kullanılamaz (kabul kriteri 6'nın entity tarafı).</summary>
    [Fact]
    public async Task Consumed_approval_should_not_be_consumed_twice()
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);

        var authorization = await ApproveCutoverAsync(ouId, boxId);

        Guid packageId = default;
        await WithUnitOfWorkAsync(async () => packageId = (await _builder.BuildAsync(boxId)).Id);

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.ConsumeAsync(ouId, boxId, packageId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            // Tüketilmiş onay artık AÇIK değil: ikinci tüketim "onay yok" der.
            var exception = await Should.ThrowAsync<BusinessException>(
                () => _manager.ConsumeAsync(ouId, boxId, packageId));

            exception.Code.ShouldBe(SyncErrorCodes.CutoverAuthorizationMissing);
        });
    }

    /// <summary>Onay, kutunun fiilen uyguladığı paket DIŞINDAKİ bir paketle tüketilemez.</summary>
    [Fact]
    public async Task Approval_should_not_be_consumed_with_another_package()
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);

        await ApproveCutoverAsync(ouId, boxId);
        await WithUnitOfWorkAsync(() => _builder.BuildAsync(boxId));

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Should.ThrowAsync<BusinessException>(
                () => _manager.ConsumeAsync(ouId, boxId, Guid.NewGuid()));

            exception.Code.ShouldBe(SyncErrorCodes.CutoverAuthorizationPackageMismatch);
        });
    }

    /// <summary>Tüketilmiş onay geri alınamaz; geçmişi yeniden yazmak denetim izini bozardı.</summary>
    [Fact]
    public async Task Consumed_approval_should_not_be_revoked()
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);

        var authorization = await ApproveCutoverAsync(ouId, boxId);

        Guid packageId = default;
        await WithUnitOfWorkAsync(async () => packageId = (await _builder.BuildAsync(boxId)).Id);
        await WithUnitOfWorkAsync(() => _manager.ConsumeAsync(ouId, boxId, packageId));

        await WithUnitOfWorkAsync(async () =>
        {
            _ouScope.CommitAccessibleOrganizationUnitIds(new[] { ouId });

            var exception = await Should.ThrowAsync<BusinessException>(
                () => _manager.RevokeAsync(authorization.Id, "artık istemiyoruz"));

            exception.Code.ShouldBe(SyncErrorCodes.CutoverAuthorizationAlreadyConsumed);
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

        return boxId;
    }
}
