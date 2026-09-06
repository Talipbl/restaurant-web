using System;
using System.Reflection;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Sync;
using Shouldly;
using Xunit;

namespace Restaurant.Shared.Tests.ApplicationServices;

public class OfflineSalesSyncContract_Tests
{
    [Theory]
    [InlineData(typeof(CashSessionAppService), nameof(CashSessionAppService.OpenAsync))]
    [InlineData(typeof(CashSessionAppService), nameof(CashSessionAppService.CloseAsync))]
    [InlineData(typeof(CashSessionAppService), nameof(CashSessionAppService.AddMovementAsync))]
    [InlineData(typeof(BusinessDayAppService), nameof(BusinessDayAppService.OpenAsync))]
    [InlineData(typeof(BusinessDayAppService), nameof(BusinessDayAppService.CloseAsync))]
    public void Offline_Prerequisite_Mutation_Should_Declare_Sync_Command(Type serviceType, string methodName)
    {
        var method = serviceType.GetMethod(methodName);

        method.ShouldNotBeNull();
        method!.GetCustomAttribute<SyncCommandAttribute>().ShouldNotBeNull();
    }
}
