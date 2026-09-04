using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Shouldly;
using System;
using Volo.Abp;
using Xunit;

namespace Restaurant.Devices.Tests.Entities;

/// <summary>
/// bkz. REST-281 - kutu içi cihaz komut kuyruğunun davranış kuralları. Saf domain testleri,
/// veritabanı gerektirmiyor. Zaman dışarıdan verildiği için kira ve backoff hesapları
/// deterministik doğrulanıyor.
/// </summary>
public class DeviceCommand_Tests
{
    private static readonly DateTime T0 = new(2026, 9, 3, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Backoff = TimeSpan.FromSeconds(5);

    /* ========================================
     * KİRALAMA (LEASE)
     * ======================================== */

    [Fact]
    public void New_Command_Should_Be_Claimable_Immediately()
    {
        var command = NewCommand();

        command.Status.ShouldBe(DeviceCommandStatus.Pending);
        command.IsClaimable(T0).ShouldBeTrue();
    }

    [Fact]
    public void Claim_Should_Take_Lease_And_Count_Attempt()
    {
        var command = NewCommand();

        command.Claim("worker-1", T0, Lease);

        command.Status.ShouldBe(DeviceCommandStatus.Claimed);
        command.LeaseOwner.ShouldBe("worker-1");
        command.LeaseExpiresAt.ShouldBe(T0.Add(Lease));
        command.AttemptCount.ShouldBe(1);
    }

    /// <summary>Kirası sürerken ikinci bir çalışan aynı işi alamaz.</summary>
    [Fact]
    public void Claimed_Command_Should_Not_Be_Claimable_While_Lease_Holds()
    {
        var command = NewCommand();
        command.Claim("worker-1", T0, Lease);

        command.IsClaimable(T0.AddMinutes(1)).ShouldBeFalse();

        var exception = Should.Throw<BusinessException>(
            () => command.Claim("worker-2", T0.AddMinutes(1), Lease));
        exception.Code.ShouldBe(DevicesErrorCodes.DeviceCommandNotClaimable);
    }

    /// <summary>
    /// İşlem ortasında ölen bir çalışan işi sonsuza dek kilitlememeli: kira düşünce iş yeniden
    /// alınabilir hâle gelir.
    /// </summary>
    [Fact]
    public void Expired_Lease_Should_Make_Command_Claimable_Again()
    {
        var command = NewCommand();
        command.Claim("worker-1", T0, Lease);

        var afterExpiry = T0.Add(Lease).AddSeconds(1);

        command.IsClaimable(afterExpiry).ShouldBeTrue();
        command.Claim("worker-2", afterExpiry, Lease);

        command.LeaseOwner.ShouldBe("worker-2");
        command.AttemptCount.ShouldBe(2);
    }

    /* ========================================
     * BAŞARI VE KESİN BAŞARISIZLIK
     * ======================================== */

    [Fact]
    public void Complete_Should_Clear_Lease_And_Become_Terminal()
    {
        var command = NewCommand();
        command.Claim("worker-1", T0, Lease);

        command.Complete(T0.AddSeconds(3));

        command.Status.ShouldBe(DeviceCommandStatus.Succeeded);
        command.CompletedAt.ShouldBe(T0.AddSeconds(3));
        command.LeaseOwner.ShouldBeNull();
        command.IsClaimable(T0.AddHours(1)).ShouldBeFalse();
    }

    /// <summary>Tamamlanmış iş ikinci kez sonuçlandırılamaz - aynı fiş iki kez basılmasın.</summary>
    [Fact]
    public void Completed_Command_Should_Reject_Further_Transitions()
    {
        var command = NewCommand();
        command.Claim("worker-1", T0, Lease);
        command.Complete(T0);

        var exception = Should.Throw<BusinessException>(() => command.Complete(T0));
        exception.Code.ShouldBe(DevicesErrorCodes.DeviceCommandAlreadyCompleted);
    }

    /// <summary>Kesin başarısızlık tekrar denenir ve backoff üstel büyür.</summary>
    [Fact]
    public void Fail_Should_Schedule_Retry_With_Exponential_Backoff()
    {
        var command = NewCommand();

        command.Claim("worker-1", T0, Lease);
        command.Fail("kağıt yok", T0, maxAttempts: 5, baseBackoff: Backoff);

        command.Status.ShouldBe(DeviceCommandStatus.Failed);
        command.NextAttemptAt.ShouldBe(T0.Add(Backoff));
        command.IsClaimable(T0).ShouldBeFalse();
        command.IsClaimable(T0.Add(Backoff)).ShouldBeTrue();

        command.Claim("worker-1", T0.Add(Backoff), Lease);
        command.Fail("kağıt yok", T0.Add(Backoff), maxAttempts: 5, baseBackoff: Backoff);

        // İkinci başarısızlıkta bekleme iki katına çıkar.
        command.NextAttemptAt.ShouldBe(T0.Add(Backoff).Add(Backoff * 2));
    }

    /// <summary>Deneme hakkı tükendiğinde iş dead-letter'a düşer; sonsuz döngüde cihaz dövülmez.</summary>
    [Fact]
    public void Fail_Should_DeadLetter_When_Attempts_Are_Exhausted()
    {
        var command = NewCommand();
        var now = T0;

        for (var i = 0; i < 3; i++)
        {
            command.Claim("worker-1", now, Lease);
            command.Fail("kağıt yok", now, maxAttempts: 3, baseBackoff: Backoff);
            now = command.NextAttemptAt ?? now;
        }

        command.Status.ShouldBe(DeviceCommandStatus.DeadLettered);
        command.AttemptCount.ShouldBe(3);
        command.NextAttemptAt.ShouldBeNull();
        command.IsClaimable(now.AddHours(1)).ShouldBeFalse();
    }

    /* ========================================
     * BELİRSİZ SONUÇ
     * ======================================== */

    /// <summary>
    /// Belirsiz sonuç otomatik tekrar edilmez: ödemede tekrar denemek ikinci bir tahsilat demektir.
    /// İş kuyruktan çıkar ve mutabakat bekler.
    /// </summary>
    [Fact]
    public void Unknown_Should_Not_Be_Retried_Automatically()
    {
        var command = NewCommand(DeviceCommandType.StartPayment);
        command.Claim("worker-1", T0, Lease);

        command.MarkUnknown("cevap kayboldu", T0);

        command.Status.ShouldBe(DeviceCommandStatus.Unknown);
        command.NextAttemptAt.ShouldBeNull();
        command.IsClaimable(T0.AddHours(1)).ShouldBeFalse();
    }

    [Fact]
    public void ResolveUnknown_Should_Close_The_Command_With_Real_Outcome()
    {
        var command = NewCommand(DeviceCommandType.StartPayment);
        command.Claim("worker-1", T0, Lease);
        command.MarkUnknown("cevap kayboldu", T0);

        command.ResolveUnknown(succeeded: true, "sağlayıcı sorgusu: onaylandı", T0.AddMinutes(5));

        command.Status.ShouldBe(DeviceCommandStatus.Succeeded);
        command.CompletedAt.ShouldBe(T0.AddMinutes(5));
    }

    [Fact]
    public void ResolveUnknown_Should_Reject_Commands_That_Are_Not_Unknown()
    {
        var command = NewCommand();
        command.Claim("worker-1", T0, Lease);

        var exception = Should.Throw<BusinessException>(
            () => command.ResolveUnknown(succeeded: true, null, T0));
        exception.Code.ShouldBe(DevicesErrorCodes.DeviceCommandNotResolvable);
    }

    private static DeviceCommand NewCommand(DeviceCommandType type = DeviceCommandType.Print)
    {
        return new DeviceCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            type,
            $"idem-{Guid.NewGuid():N}",
            "{}",
            T0);
    }
}
