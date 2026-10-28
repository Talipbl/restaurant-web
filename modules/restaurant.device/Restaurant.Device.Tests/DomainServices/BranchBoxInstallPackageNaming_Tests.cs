using Restaurant.Devices.Rollout;
using Shouldly;
using System.Linq;
using Xunit;

namespace Restaurant.Devices.Tests.DomainServices;

/// <summary>Kutu kurulum paketinin adı yalnız ASCII harf, rakam, tire ve nokta taşır (spec 0018 R11).</summary>
public class BranchBoxInstallPackageNaming_Tests
{
    [Theory]
    [InlineData("Kadıköy Şube 1", "BranchBox-Installer-Kadikoy-Sube-1-2.5.0.zip")]
    [InlineData("ÇAĞLAYAN / İç Ğüöş", "BranchBox-Installer-CAGLAYAN-Ic-Guos-2.5.0.zip")]
    [InlineData("  (Merkez) kutu!  ", "BranchBox-Installer-Merkez-kutu-2.5.0.zip")]
    [InlineData("Box-01", "BranchBox-Installer-Box-01-2.5.0.zip")]
    [InlineData("???", "BranchBox-Installer-kutu-2.5.0.zip")]
    public void Should_Produce_Ascii_File_Name_Part(string boxName, string expected)
    {
        var fileName = BranchBoxInstallPackageNaming.GetFileName(boxName, "2.5.0");

        fileName.ShouldBe(expected);
        fileName.All(x => x is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '.').ShouldBeTrue();
    }
}
