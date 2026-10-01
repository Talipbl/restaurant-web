using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Services;
using Shouldly;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Restaurant.Devices.Tests.DomainServices;

/// <summary>
/// bkz. REST-319 - enrollment ile aktivasyonun ayrılması:
/// <c>Pending → Enrolled → Syncing → Ready → Active</c> (yan dal <c>Failed</c>).
///
/// <para>
/// Buradaki testlerin ortak derdi tek bir cümle: <b>kimliğin geçerli olması ile şubenin yazma
/// otoritesinin kutuda olması ayrı sorulardır.</b> İkisi tek bir <c>Status == Active</c>
/// kontrolüne bağlıyken kutu, başlangıç paketini indirmeden satışa açılıyordu.
/// </para>
/// </summary>
public class BranchBoxManager_Activation_Tests : DevicesIntegrationTestBase
{
    private readonly BranchBoxManager _manager;
    private readonly IRepository<BranchBox, Guid> _boxRepository;
    private readonly ISettingManager _settingManager;

    public BranchBoxManager_Activation_Tests()
    {
        _manager = GetRequiredService<BranchBoxManager>();
        _boxRepository = GetRequiredService<IRepository<BranchBox, Guid>>();
        _settingManager = GetRequiredService<ISettingManager>();
    }

    /* ========================================
     * ROLLOUT BAYRAĞI
     * ======================================== */

    /// <summary>
    /// Bayrak KAPALIYKEN eski davranış birebir korunur. Bu, kararın en önemli yarısı: bootstrap
    /// hattı sahada çalışır hâle gelmeden bayrağı açmak, provizyonlanan her kutuyu aktive
    /// edilemez hâlde bırakırdı.
    /// </summary>
    [Fact]
    public async Task Enrollment_Should_Activate_Directly_When_Bootstrap_Not_Required()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var (enrolled, _) = await EnrollNewBoxAsync();

            enrolled.Status.ShouldBe(BranchBoxStatus.Active);
            enrolled.ActivatedAt.ShouldNotBeNull();
        });
    }

    [Fact]
    public async Task Enrollment_Should_Stop_At_Enrolled_When_Bootstrap_Required()
    {
        await RequireBootstrapAsync();

        await WithUnitOfWorkAsync(async () =>
        {
            var (enrolled, credential) = await EnrollNewBoxAsync();

            enrolled.Status.ShouldBe(BranchBoxStatus.Enrolled);

            // Kimlik verilmiştir — kutu bağlanabilir; ama yazma otoritesi devredilmemiştir.
            enrolled.CredentialHash.ShouldNotBeNull();
            enrolled.ActivatedAt.ShouldBeNull();
            credential.ShouldNotBeNullOrWhiteSpace();
        });
    }

    /* ========================================
     * ERİŞİM SEVİYESİ
     * ======================================== */

    /// <summary>
    /// Bootstrap paketini indiren uç noktalar <c>Connectable</c> ister; kutu o sırada tanım
    /// gereği henüz <c>Active</c> değildir. Satış ve komut gönderimi ise <c>Active</c> ister.
    /// </summary>
    [Fact]
    public async Task Enrolled_Box_Should_Be_Connectable_But_Not_Active()
    {
        await RequireBootstrapAsync();

        await WithUnitOfWorkAsync(async () =>
        {
            var (box, credential) = await EnrollNewBoxAsync();

            (await _manager.ValidateCredentialAsync(
                box.Id, credential, BranchBoxAccessLevel.Connectable)).ShouldBeTrue();

            (await _manager.ValidateCredentialAsync(
                box.Id, credential, BranchBoxAccessLevel.Active)).ShouldBeFalse();

            // Varsayılan seviye Active'dir: yeni bir uç nokta kazara gevşek seviyeye düşmesin.
            (await _manager.ValidateCredentialAsync(box.Id, credential)).ShouldBeFalse();
        });
    }

    /// <summary>
    /// Heartbeat artık Active'e bağlı değil: Syncing durumundaki kutu da ilerlemesini
    /// bildirebilmeli, yoksa yönetim ekranı aktarım yapan bir kutuyu hiç göremez.
    /// </summary>
    [Fact]
    public async Task Heartbeat_Should_Be_Accepted_While_Bootstrapping()
    {
        await RequireBootstrapAsync();

        await WithUnitOfWorkAsync(async () =>
        {
            var (box, _) = await EnrollNewBoxAsync();
            await _manager.BeginBootstrapAsync(box.Id);

            var beating = await _manager.RecordHeartbeatAsync(
                box.Id, "1.0.0", "Windows", queueDepth: 0, terminalCount: 1, lastErrorSummary: null);

            beating.Status.ShouldBe(BranchBoxStatus.Syncing);
            beating.LastSeenAt.ShouldNotBeNull();
        });
    }

    /* ========================================
     * DURUM GEÇİŞLERİ
     * ======================================== */

    [Fact]
    public async Task Bootstrap_Should_Walk_From_Enrolled_To_Active()
    {
        await RequireBootstrapAsync();

        await WithUnitOfWorkAsync(async () =>
        {
            var (box, _) = await EnrollNewBoxAsync();

            (await _manager.BeginBootstrapAsync(box.Id)).Status.ShouldBe(BranchBoxStatus.Syncing);
            (await _manager.MarkBootstrapReadyAsync(box.Id)).Status.ShouldBe(BranchBoxStatus.Ready);

            var active = await _manager.ActivateAsync(box.Id);

            active.Status.ShouldBe(BranchBoxStatus.Active);
            active.ActivatedAt.ShouldNotBeNull();
        });
    }

    /// <summary>Kabul kriteri 4: bootstrap ve doğrulamalar bitmeden Active yapılamaz.</summary>
    [Theory]
    [InlineData(false)] // Enrolled - paket hiç indirilmedi
    [InlineData(true)]  // Syncing  - aktarım sürüyor, doğrulama geçmedi
    public async Task Activation_Should_Be_Rejected_Before_Ready(bool startBootstrap)
    {
        await RequireBootstrapAsync();

        await WithUnitOfWorkAsync(async () =>
        {
            var (box, _) = await EnrollNewBoxAsync();

            if (startBootstrap)
            {
                await _manager.BeginBootstrapAsync(box.Id);
            }

            var exception = await Should.ThrowAsync<BusinessException>(
                () => _manager.ActivateAsync(box.Id));

            exception.Code.ShouldBe(DevicesErrorCodes.BranchBoxNotReadyForActivation);

            // Reddedilen deneme durumu DEĞİŞTİRMEZ.
            var stored = await _boxRepository.GetAsync(box.Id);
            stored.Status.ShouldBe(startBootstrap ? BranchBoxStatus.Syncing : BranchBoxStatus.Enrolled);
            stored.ActivatedAt.ShouldBeNull();
        });
    }

    /// <summary>
    /// bkz. REST-331 - yeniden deneme manifest isteğiyle başlar; manifest ucu Connectable ister.
    /// <c>Failed</c> Connectable sayılmazsa kutu ne manifesti ne kimlik snapshot'ını alabilir,
    /// yeniden deneme ilk adımda 403/"Kutu tanınmadı" ile ölür. Aynı zamanda yazma otoritesi
    /// devredilmemiştir: Active seviyesini karşılamaz.
    /// </summary>
    [Fact]
    public async Task Failed_Box_Should_Stay_Connectable_So_The_Retry_Can_Start()
    {
        await RequireBootstrapAsync();

        Guid boxId = default;
        var credential = string.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var (box, secret) = await EnrollNewBoxAsync();
            await _manager.BeginBootstrapAsync(box.Id);
            boxId = box.Id;
            credential = secret;
        });

        await _manager.MarkBootstrapFailedAsync(boxId, "Sync:Bootstrap:CatalogIncomplete");

        await WithUnitOfWorkAsync(async () =>
        {
            (await _boxRepository.GetAsync(boxId)).Status.ShouldBe(BranchBoxStatus.Failed);

            (await _manager.ValidateCredentialAsync(
                boxId, credential, BranchBoxAccessLevel.Connectable)).ShouldBeTrue();

            (await _manager.ValidateCredentialAsync(
                boxId, credential, BranchBoxAccessLevel.Active)).ShouldBeFalse();
        });
    }

    /// <summary>
    /// Kabul kriteri 6'nın durum makinesi tarafı: başarısızlık bir çıkmaz değil, yeniden
    /// denenebilen bir duraktır ve önceki hata kodu yeni denemede temizlenir.
    ///
    /// <para>
    /// <b>Adımlar bilerek AYRI iş birimlerinde.</b> <see cref="BranchBoxManager.MarkBootstrapFailedAsync"/>
    /// kendi iş birimini açar (çağıranın işlemi geri alınacağı için); aynı iş biriminde hemen
    /// okumak, dış <c>DbContext</c>'in change tracker'ındaki ESKİ örneği verir ve test "Syncing"
    /// görür. Gerçek kullanım da böyledir: hatayı yazan tur biter, sonraki tur yeniden okur.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Failed_Bootstrap_Should_Be_Retryable()
    {
        await RequireBootstrapAsync();

        Guid boxId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var (box, _) = await EnrollNewBoxAsync();
            await _manager.BeginBootstrapAsync(box.Id);
            boxId = box.Id;
        });

        // Hata yolunun kendi iş birimi: çağıranın işlemi geri alınsa bile bu kayıt kalır.
        await _manager.MarkBootstrapFailedAsync(boxId, "Bootstrap:ChunkHashMismatch");

        await WithUnitOfWorkAsync(async () =>
        {
            var failed = await _boxRepository.GetAsync(boxId);
            failed.Status.ShouldBe(BranchBoxStatus.Failed);
            failed.BootstrapFailureCode.ShouldBe("Bootstrap:ChunkHashMismatch");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var retried = await _manager.BeginBootstrapAsync(boxId);
            retried.Status.ShouldBe(BranchBoxStatus.Syncing);
            retried.BootstrapFailureCode.ShouldBeNull();
        });
    }

    /// <summary>
    /// Geçiş tablosunun default-deny tarafı: <c>Ready</c>'ye ulaşmış bir kutu doğrudan
    /// <c>Failed</c>'a düşürülemez, yeniden denemeye <c>Syncing</c> üzerinden döner.
    /// </summary>
    [Fact]
    public async Task Invalid_Transition_Should_Be_Rejected()
    {
        await RequireBootstrapAsync();

        await WithUnitOfWorkAsync(async () =>
        {
            var (box, _) = await EnrollNewBoxAsync();
            await _manager.BeginBootstrapAsync(box.Id);
            await _manager.MarkBootstrapReadyAsync(box.Id);

            var exception = await Should.ThrowAsync<BusinessException>(
                () => _manager.MarkBootstrapFailedAsync(box.Id, "Bootstrap:Whatever"));

            exception.Code.ShouldBe(DevicesErrorCodes.BranchBoxInvalidStateTransition);
        });
    }

    /// <summary>
    /// İptal kalıcıdır ve durum makinesinin üstündedir: çalınmış bir kutu hangi durumda olursa
    /// olsun iptal edilebilmeli, ama iptalden sonra hiçbir geçişle diriltilememelidir.
    /// </summary>
    [Fact]
    public async Task Revoked_Box_Should_Not_Re_Enter_Lifecycle()
    {
        await RequireBootstrapAsync();

        await WithUnitOfWorkAsync(async () =>
        {
            var (box, _) = await EnrollNewBoxAsync();
            await _manager.BeginBootstrapAsync(box.Id);
            await _manager.RevokeAsync(box.Id, "Kutu çalındı");

            var exception = await Should.ThrowAsync<BusinessException>(
                () => _manager.BeginBootstrapAsync(box.Id));

            exception.Code.ShouldBe(DevicesErrorCodes.BranchBoxRevoked);
        });
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private async Task RequireBootstrapAsync()
    {
        // Varsayılan "false"; "true" yazdığımız için ABP satırı silmiyor (varsayılana EŞİT değer
        // yazılsaydı satır silinirdi ve forceToSet gerekirdi - bkz. CLAUDE.md).
        await _settingManager.SetForCurrentTenantAsync(
            DevicesSettings.RequireBootstrapBeforeActivation, "true");
    }

    private async Task<(BranchBox Box, string Credential)> EnrollNewBoxAsync()
    {
        var box = await _manager.CreateAsync(Guid.NewGuid(), "Kutu");
        var token = await _manager.IssueEnrollmentTokenAsync(box.Id);

        return await _manager.EnrollAsync(box.Id, token);
    }
}
