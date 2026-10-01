using Restaurant.BranchBox.Cloud;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Tests;

public sealed class BranchBoxCloudRetryPolicy_Tests
{
    [Fact]
    public void Retry_Delay_Should_Double_And_Stop_At_Maximum()
    {
        var maximum = TimeSpan.FromMinutes(5);

        BranchBoxCloudRetryPolicy.NextDelay(TimeSpan.FromSeconds(10), maximum)
            .ShouldBe(TimeSpan.FromSeconds(20));
        BranchBoxCloudRetryPolicy.NextDelay(TimeSpan.FromMinutes(4), maximum)
            .ShouldBe(maximum);
        BranchBoxCloudRetryPolicy.NextDelay(maximum, maximum)
            .ShouldBe(maximum);
    }

    [Fact]
    public void Jitter_Should_Stay_Within_Twenty_Percent_Window()
    {
        var delay = TimeSpan.FromSeconds(10);

        BranchBoxCloudRetryPolicy.AddJitter(delay, 0).ShouldBe(TimeSpan.FromSeconds(8));
        BranchBoxCloudRetryPolicy.AddJitter(delay, 0.5).ShouldBe(delay);
        BranchBoxCloudRetryPolicy.AddJitter(delay, 0.999).ShouldBeLessThan(TimeSpan.FromSeconds(12));
    }
}
