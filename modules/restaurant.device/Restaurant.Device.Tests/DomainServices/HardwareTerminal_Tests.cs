using System;
using Restaurant.Devices.Entities;
using Shouldly;
using Xunit;

namespace Restaurant.Devices.Tests.DomainServices;

public class HardwareTerminal_Tests
{
    [Fact]
    public void Terminal_saat_sapmasi_esigi_asinca_satisi_engellemeden_uyari_uretmelidir()
    {
        var boxTime = new DateTime(2026, 9, 6, 12, 0, 0, DateTimeKind.Utc);
        var terminal = new HardwareTerminal(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Kasa 1");

        terminal.RecordClockObservation(boxTime, boxTime.AddMinutes(3), TimeSpan.FromMinutes(2));

        terminal.IsClockSkewed.ShouldBeTrue();
        terminal.LastClockSkewMilliseconds.ShouldBe(180_000);
        terminal.LastSeenAt.ShouldBe(boxTime);
    }

    [Fact]
    public void Terminal_saat_sapmasi_normale_donunce_uyari_temizlenmelidir()
    {
        var boxTime = new DateTime(2026, 9, 6, 12, 0, 0, DateTimeKind.Utc);
        var terminal = new HardwareTerminal(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Kasa 1");
        terminal.RecordClockObservation(boxTime, boxTime.AddMinutes(3), TimeSpan.FromMinutes(2));

        terminal.RecordClockObservation(boxTime.AddMinutes(1), boxTime.AddMinutes(1).AddSeconds(10), TimeSpan.FromMinutes(2));

        terminal.IsClockSkewed.ShouldBeFalse();
    }
}
