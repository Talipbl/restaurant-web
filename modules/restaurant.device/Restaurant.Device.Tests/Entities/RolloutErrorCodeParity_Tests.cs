using Restaurant.Devices.Packaging;
using Restaurant.Devices.Rollout;
using Shouldly;
using Xunit;

namespace Restaurant.Devices.Tests.Entities;

/// <summary>
/// bkz. REST-331 Faz 3 - kutu (<see cref="BranchBoxRolloutErrorCodes"/>, ABP'li Domain.Shared) ve
/// UpdateAgent (<see cref="UpdateAgentErrorCodes"/>, ABP'siz paket kütüphanesi) aynı paket
/// arızasını AYNI kodla bildirmeli: bulut hangi tarafın yakaladığına bakmadan aynı sorunu görmeli.
/// İki sınıf ayrı projelerde olduğu için ayrışmayı yalnız bu test yakalar.
/// </summary>
public class RolloutErrorCodeParity_Tests
{
    [Fact]
    public void Shared_Package_Error_Codes_Should_Match()
    {
        UpdateAgentErrorCodes.PackageHashMismatch.ShouldBe(BranchBoxRolloutErrorCodes.PackageHashMismatch);
        UpdateAgentErrorCodes.SignatureInvalid.ShouldBe(BranchBoxRolloutErrorCodes.SignatureInvalid);
        UpdateAgentErrorCodes.SigningKeyMissing.ShouldBe(BranchBoxRolloutErrorCodes.SigningKeyMissing);
        UpdateAgentErrorCodes.VersionMismatch.ShouldBe(BranchBoxRolloutErrorCodes.VersionMismatch);
        UpdateAgentErrorCodes.Incompatible.ShouldBe(BranchBoxRolloutErrorCodes.Incompatible);
    }
}
