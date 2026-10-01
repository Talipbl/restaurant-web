using System;

namespace Restaurant.Devices.Tests;

/// <summary>
/// bkz. REST-310 - worker testlerinin paylaştığı sabitler.
///
/// Worker'ın şubesi yapılandırmadan gelir ve çalışırken değişmez; testin sıraya aldığı komut da
/// AYNI şubede olmak zorundadır, yoksa worker onu hiç görmez. Bu yüzden şube kimliği testler
/// arasında paylaşılan tek bir sabittir.
/// </summary>
public static class DevicesTestData
{
    public static readonly Guid WorkerOrganizationUnitId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    public const string SimulatorDriverKey = "simulator";
}
