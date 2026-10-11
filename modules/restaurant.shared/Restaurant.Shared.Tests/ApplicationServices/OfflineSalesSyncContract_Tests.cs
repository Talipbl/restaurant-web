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
    public void Should_Run_As_Branch_Operation_Without_Sync_Command(Type serviceType, string methodName)
    {
        var method = serviceType.GetMethod(methodName);

        // Kasa ve iş günü kutudan olay olarak gider; işlem zamanını kutu saatinden alması için şube işlemidir.
        method.ShouldNotBeNull();
        method!.GetCustomAttribute<BranchOperationAttribute>().ShouldNotBeNull();
        method.GetCustomAttribute<SyncCommandAttribute>().ShouldBeNull();
    }
}
