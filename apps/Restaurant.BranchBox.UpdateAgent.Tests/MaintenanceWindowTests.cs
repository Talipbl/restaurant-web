using Restaurant.BranchBox.UpdateAgent;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.UpdateAgent.Tests;

/// <summary>bkz. REST-331 Faz 3 - bakım penceresi kiracının saat diliminde hesaplanır.</summary>
public sealed class MaintenanceWindowTests
{
    [Theory]
    [InlineData(3, 30, true)]
    [InlineData(2, 59, false)]
    [InlineData(5, 0, false)]   // bitiş dahil değil
    [InlineData(14, 0, false)]
    public void Window_Should_Be_Evaluated_In_Utc(int hour, int minute, bool expected)
    {
        MaintenanceWindow.IsOpen(new DateTime(2026, 9, 18, hour, minute, 0, DateTimeKind.Utc), "03:00", "05:00", "UTC")
            .ShouldBe(expected);
    }

    /// <summary>İstanbul UTC+3: 00:30 UTC yerelde 03:30'dur, pencerenin içindedir.</summary>
    [Fact]
    public void Window_Should_Use_Tenant_Time_Zone()
    {
        var utc = new DateTime(2026, 9, 18, 0, 30, 0, DateTimeKind.Utc);

        MaintenanceWindow.IsOpen(utc, "03:00", "05:00", "Europe/Istanbul").ShouldBeTrue();
        MaintenanceWindow.IsOpen(utc, "03:00", "05:00", "UTC").ShouldBeFalse();
    }

    [Theory]
    [InlineData(23, 30, true)]
    [InlineData(1, 0, true)]
    [InlineData(5, 0, false)]
    [InlineData(12, 0, false)]
    public void Window_Crossing_Midnight_Should_Wrap(int hour, int minute, bool expected)
    {
        MaintenanceWindow.IsOpen(new DateTime(2026, 9, 18, hour, minute, 0, DateTimeKind.Utc), "23:00", "05:00", "UTC")
            .ShouldBe(expected);
    }

    /// <summary>Başlangıç = bitiş "her an" demek DEĞİLDİR; yanlış ayar gün ortasında kurulum açmamalı.</summary>
    [Theory]
    [InlineData("03:00", "03:00")]
    [InlineData("bozuk", "05:00")]
    [InlineData("25:00", "05:00")]
    public void Invalid_Or_Empty_Window_Should_Be_Closed(string start, string end)
    {
        MaintenanceWindow.IsOpen(new DateTime(2026, 9, 18, 3, 30, 0, DateTimeKind.Utc), start, end, "UTC")
            .ShouldBeFalse();
    }

    [Fact]
    public void Unknown_Time_Zone_Should_Fall_Back_To_Utc()
    {
        MaintenanceWindow.IsOpen(new DateTime(2026, 9, 18, 3, 30, 0, DateTimeKind.Utc), "03:00", "05:00", "Mars/Olympus")
            .ShouldBeTrue();
    }
}
