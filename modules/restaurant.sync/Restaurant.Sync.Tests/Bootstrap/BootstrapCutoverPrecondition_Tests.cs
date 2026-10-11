using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Shouldly;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Açık sipariş, açık kasa oturumu veya açık iş günü varken
/// geçiş reddedilir ve hangi kayıtların engel olduğu güvenli biçimde raporlanır.
///
/// <para>
/// Kontrolün sunucuda olması kritik: kutu ağdan kopukken açtığı bir adisyonu bildirememiş
/// olabilir, ama cutover tanım gereği kutunun yazma otoritesini HENÜZ ALMADIĞI andır —
/// dolayısıyla açık kayıtların tek kaynağı buluttur.
/// </para>
/// </summary>
public class BootstrapCutoverPrecondition_Tests : SyncIntegrationTestBase
{
    private readonly BootstrapCutoverPreconditionChecker _checker;
    private readonly BusinessDayManager _businessDayManager;
    private readonly CashSessionManager _cashSessionManager;

    public BootstrapCutoverPrecondition_Tests()
    {
        _checker = GetRequiredService<BootstrapCutoverPreconditionChecker>();
        _businessDayManager = GetRequiredService<BusinessDayManager>();
        _cashSessionManager = GetRequiredService<CashSessionManager>();
    }

    [Fact]
    public async Task Clean_branch_should_satisfy_the_preconditions()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _checker.CheckAsync(ouId);

            result.IsSatisfied.ShouldBeTrue();
            result.OpenOrderCount.ShouldBe(0);
            result.OpenCashSessionCount.ShouldBe(0);
            result.IsBusinessDayOpen.ShouldBeFalse();

            await Should.NotThrowAsync(() => _checker.EnsureSatisfiedAsync(ouId));
        });
    }

    [Fact]
    public async Task Open_business_day_should_block_the_cutover()
    {
        var ouId = Guid.NewGuid();

        using (AsCloudWrite())
        {
            await WithUnitOfWorkAsync(() =>
                _businessDayManager.OpenDayAsync(ouId, Guid.NewGuid(), DateTime.UtcNow));
        }

        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _checker.CheckAsync(ouId);
            result.IsBusinessDayOpen.ShouldBeTrue();
            result.IsSatisfied.ShouldBeFalse();

            (await Should.ThrowAsync<BusinessException>(() => _checker.EnsureSatisfiedAsync(ouId)))
                .Code.ShouldBe(SyncErrorCodes.BootstrapCutoverPreconditionsFailed);
        });
    }

    [Fact]
    public async Task Open_cash_session_should_block_the_cutover()
    {
        var ouId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        using (AsCloudWrite())
        {
            await WithUnitOfWorkAsync(() =>
                _cashSessionManager.OpenSessionAsync(ouId, cashierId, 100m, cashierId, DateTime.UtcNow));
        }

        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _checker.CheckAsync(ouId);

            result.OpenCashSessionCount.ShouldBe(1);
            result.IsSatisfied.ShouldBeFalse();
        });
    }

    /// <summary>
    /// Rapor <b>sayı</b> döner, kayıt kimliği veya adisyon içeriği değil — hata verisi loglara
    /// ve istemciye gidiyor, kişisel veri taşımamalı.
    /// </summary>
    [Fact]
    public async Task Failure_data_should_carry_counts_only()
    {
        var ouId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        using (AsCloudWrite())
        {
            await WithUnitOfWorkAsync(() =>
                _cashSessionManager.OpenSessionAsync(ouId, cashierId, 100m, cashierId, DateTime.UtcNow));
        }

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Should.ThrowAsync<BusinessException>(
                () => _checker.EnsureSatisfiedAsync(ouId));

            exception.Data["OpenCashSessionCount"].ShouldBe(1);
            exception.Data["OpenOrderCount"].ShouldBe(0);
            exception.Data["IsBusinessDayOpen"].ShouldBe(false);

            // Kimlik taşıyan hiçbir anahtar olmamalı.
            exception.Data.Contains("CashSessionId").ShouldBeFalse();
            exception.Data.Contains("OrderId").ShouldBeFalse();
        });
    }

    /// <summary>
    /// Bir şubenin açık kaydı BAŞKA şubenin geçişini engellememeli. Aksi hâlde işlek bir
    /// şubenin adisyonu, komşu şubenin kurulumunu süresiz bloke ederdi.
    /// </summary>
    [Fact]
    public async Task Another_branch_open_records_should_not_block_this_branch()
    {
        var busyOuId = Guid.NewGuid();
        var quietOuId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        using (AsCloudWrite())
        {
            await WithUnitOfWorkAsync(async () =>
            {
                await _businessDayManager.OpenDayAsync(busyOuId, Guid.NewGuid(), DateTime.UtcNow);
                await _cashSessionManager.OpenSessionAsync(busyOuId, cashierId, 100m, cashierId, DateTime.UtcNow);
            });
        }

        await WithUnitOfWorkAsync(async () =>
            (await _checker.CheckAsync(quietOuId)).IsSatisfied.ShouldBeTrue());
    }
}
