using Restaurant.Shared.Controllers;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Tests;

public class BranchBoxCashSessionHttpSurface_Tests
{
    [Theory]
    [InlineData("GetSessionReportAsync")]
    [InlineData("GetCashierComparisonAsync")]
    [InlineData("ExportSessionReportAsync")]
    public void Cloud_Report_Actions_Should_Not_Be_Published_By_BranchBox(string methodName)
    {
        typeof(CashSessionController).GetMethod(methodName).ShouldBeNull();
    }
}
