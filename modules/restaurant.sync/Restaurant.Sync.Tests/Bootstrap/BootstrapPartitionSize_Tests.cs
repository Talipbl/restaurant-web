using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Restaurant.Sync.Bootstrap;
using Shouldly;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Parti boyutu ayarı kutunun yapılandırmasından, kutu host'unun kullandığı bağlayıcıdan geçerek
/// okunur (<c>BranchBoxModule.ConfigureBootstrap</c>: <c>GetSection(...).Bind(...)</c>). Geçersiz değer
/// aktarımı durdurmaz; varsayılan kullanılır ve uyarı yazılır.
/// </summary>
public class BootstrapPartitionSize_Tests
{
    [Fact]
    public void Should_Return_Default_Without_Warning_When_Key_Is_Missing()
    {
        var (size, warnings) = Resolve(new Dictionary<string, string?>());

        size.ShouldBe(BootstrapPartitionSize.DefaultValue);
        size.ShouldBe(2000);
        warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Should_Use_Configured_Value_Without_Warning_When_Setting_Is_500()
    {
        var (size, warnings) = Resolve(new Dictionary<string, string?> { [Key] = "500" });

        size.ShouldBe(500);
        warnings.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("2,5")]
    public void Should_Fall_Back_To_Default_And_Warn_When_Setting_Is_Invalid(string configured)
    {
        var (size, warnings) = Resolve(new Dictionary<string, string?> { [Key] = configured });

        size.ShouldBe(2000);
        warnings.Count.ShouldBe(1);
        warnings[0].ShouldContain("PartitionSize");
    }

    /// <summary>
    /// JSON'da açıkça <c>null</c> yazılmış değer bağlayıcıdan tanımsız gelir: kutu varsayılanı
    /// uyarısız kullanır.
    /// </summary>
    [Fact]
    public void Should_Return_Default_Without_Warning_When_Json_Value_Is_Null()
    {
        var json = "{\"BranchBox\":{\"Bootstrap\":{\"PartitionSize\":null}}}";
        var configuration = new ConfigurationBuilder()
            .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json)))
            .Build();

        var (size, warnings) = Resolve(configuration);

        size.ShouldBe(2000);
        warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Should_Use_Configured_Value_When_Json_Value_Is_A_Number()
    {
        var json = "{\"BranchBox\":{\"Bootstrap\":{\"PartitionSize\":750}}}";
        var configuration = new ConfigurationBuilder()
            .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json)))
            .Build();

        var (size, warnings) = Resolve(configuration);

        size.ShouldBe(750);
        warnings.ShouldBeEmpty();
    }

    private const string Key = BootstrapSyncOptions.SectionName + ":PartitionSize";

    private static (int Size, List<string> Warnings) Resolve(Dictionary<string, string?> values) =>
        Resolve(new ConfigurationBuilder().AddInMemoryCollection(values).Build());

    private static (int Size, List<string> Warnings) Resolve(IConfiguration configuration)
    {
        var options = new BootstrapSyncOptions();
        configuration.GetSection(BootstrapSyncOptions.SectionName).Bind(options);

        var logs = new CapturedLogs();
        var logger = new CapturingLoggerProvider(logs).CreateLogger(typeof(BootstrapPartitionSize).FullName!);

        var size = BootstrapPartitionSize.Resolve(options.PartitionSize, logger);

        return (size, logs.Entries.Where(x => x.Level == LogLevel.Warning).Select(x => x.Message).ToList());
    }
}
