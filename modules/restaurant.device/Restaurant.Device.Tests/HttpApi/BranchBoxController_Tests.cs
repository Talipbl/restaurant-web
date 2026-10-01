using Microsoft.AspNetCore.Mvc;
using Restaurant.Devices.Controllers;
using Restaurant.Devices.Dtos;
using Shouldly;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Restaurant.Devices.HttpApi;

public sealed class BranchBoxController_Tests
{
    [Fact]
    public void Enrollment_Contract_Should_Return_Validated_Scope()
    {
        var method = typeof(BranchBoxController).GetMethod(nameof(BranchBoxController.EnrollAsync))!;

        method.ReturnType.ShouldBe(typeof(Task<EnrollBranchBoxResultDto>));
        method.GetCustomAttributes(typeof(HttpPostAttribute), inherit: true)
            .Cast<HttpPostAttribute>()
            .Single()
            .Template.ShouldBe("enroll");
    }
}
