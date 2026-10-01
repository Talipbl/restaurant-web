using System;
using System.Linq;
using Restaurant.BranchBox.Cloud;
using Restaurant.Devices.Bootstrap;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Dtos;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Tests;

/// <summary>
/// bkz. REST-330 - buluta giden kanal hata metninin sızıntı sınırı ve v2 gövde boyutu.
/// </summary>
public class BranchBoxHeartbeatSanitizer_Tests
{
    [Fact]
    public void Should_Redact_Credential_Verbatim()
    {
        BranchBoxHeartbeatSanitizer.Sanitize("sır=abc hata abc", "abc")!
            .ShouldNotContain("abc");
    }

    [Fact]
    public void Should_Redact_Certificate_Private_Key_Block()
    {
        const string pem = "-----BEGIN PRIVATE KEY-----\nMIIEvQIBADANBgkqhkiG9w0BAQEFAASC\n-----END PRIVATE KEY-----";

        var sanitized = BranchBoxHeartbeatSanitizer.Sanitize("TLS yüklenemedi: " + pem, null)!;

        sanitized.ShouldNotContain("MIIEvQ");
        sanitized.ShouldNotContain("PRIVATE KEY");
        sanitized.ShouldStartWith("TLS yüklenemedi");
    }

    [Theory]
    [InlineData("PIN=4821 doğrulanamadı", "4821")]
    [InlineData("pin: 4821", "4821")]
    [InlineData("{\"password\":\"Gizli.123\"}", "Gizli.123")]
    [InlineData("secret = s3cr3t", "s3cr3t")]
    [InlineData("PinHash AQAAAAIAAYagAAAAEJ3y0VbQ8JxkqZ+9Qe7W2Q==", "AQAAAAIAAYag")]
    public void Should_Redact_Pin_Password_And_Token_Like_Values(string raw, string secret)
    {
        BranchBoxHeartbeatSanitizer.Sanitize(raw, null)!.ShouldNotContain(secret);
    }

    /// <summary>Payload gövdesi özetle taşınmaz: tavan kısa ve sabit.</summary>
    [Fact]
    public void Should_Truncate_To_Summary_Limit()
    {
        BranchBoxHeartbeatSanitizer.Sanitize(string.Join(" ", Enumerable.Repeat("satır", 500)), null)!
            .Length.ShouldBeLessThanOrEqualTo(BranchBoxChannelHealthConsts.MaxErrorSummaryLength);
    }

    [Fact]
    public void Correlation_Id_Should_Be_Deterministic_And_Channel_Scoped()
    {
        var first = BranchBoxHeartbeatSanitizer.CreateCorrelationId(BranchBoxChannel.Catalog, "zaman aşımı");
        var again = BranchBoxHeartbeatSanitizer.CreateCorrelationId(BranchBoxChannel.Catalog, "zaman aşımı");
        var other = BranchBoxHeartbeatSanitizer.CreateCorrelationId(BranchBoxChannel.Identity, "zaman aşımı");

        first.ShouldBe(again);
        first.ShouldNotBe(other);
        first!.Length.ShouldBeLessThanOrEqualTo(BranchBoxChannelHealthConsts.MaxCorrelationIdLength);
    }

    /// <summary>
    /// Sözleşmenin izin verdiği EN BÜYÜK v2 gövdesi (bütün kanallar, bütün metinler tavanda)
    /// sert sınırın altında kalmalı; kalmazsa sınır ya da sözleşme yanlış boyutlanmıştır.
    /// </summary>
    [Fact]
    public void Maximal_V2_Heartbeat_Should_Fit_Hard_Limit()
    {
        var dto = MaximalHeartbeat('x');

        BranchBoxHeartbeatPayloadGuard.Measure(dto)
            .ShouldBeLessThanOrEqualTo(BranchBoxChannelHealthConsts.MaxHeartbeatPayloadBytes);
    }

    /// <summary>
    /// Türkçe karakterler JSON'da <c>\uXXXX</c> olarak kaçışlanır ve gövdeyi altı katına
    /// çıkarabilir. Koruyucu önce serbest metin özetleri atar; kodlar ve sayaçlar kalır.
    /// </summary>
    [Fact]
    public void Guard_Should_Drop_Summaries_Before_Codes_To_Fit()
    {
        var dto = MaximalHeartbeat('ş');
        BranchBoxHeartbeatPayloadGuard.Measure(dto)
            .ShouldBeGreaterThan(BranchBoxChannelHealthConsts.MaxHeartbeatPayloadBytes);

        var fitted = BranchBoxHeartbeatPayloadGuard.Fit(dto);

        BranchBoxHeartbeatPayloadGuard.Measure(fitted)
            .ShouldBeLessThanOrEqualTo(BranchBoxChannelHealthConsts.MaxHeartbeatPayloadBytes);
        fitted.Channels!.ShouldAllBe(x => x.ErrorSummary == null && x.ErrorCode != null);
    }

    /// <summary>
    /// <paramref name="filler"/> yalnız SERBEST METİN alanlarına yazılır; sürüm, kod ve kimlik alanları
    /// gerçekte hep ASCII'dir (hash, ISO tarih, Guid, hata kodu).
    /// </summary>
    private static BranchBoxHeartbeatDto MaximalHeartbeat(char filler)
    {
        string Text(int length) => new(filler, length);
        string Ascii(int length) => new('a', length);

        return new BranchBoxHeartbeatDto
        {
            BoxId = Guid.NewGuid(),
            Credential = Ascii(43),
            Version = Ascii(32),
            OperatingSystem = Text(128),
            LastErrorSummary = Text(1024),
            ProtocolVersion = BranchBoxChannelHealthConsts.HeartbeatProtocolVersion,
            BoxTime = DateTime.UtcNow,
            Bootstrap = new BranchBoxBootstrapTelemetry
            {
                PackageId = Guid.NewGuid(),
                CurrentSectionName = Text(128),
                FailureCode = Ascii(128)
            },
            Channels = Enumerable.Range(0, BranchBoxChannelHealthConsts.MaxChannelCount)
                .Select(i => new BranchBoxChannelReport
                {
                    Channel = (BranchBoxChannel)(i + 1),
                    CapabilityVersion = 1,
                    AppliedVersion = Ascii(BranchBoxChannelHealthConsts.MaxAppliedVersionLength),
                    AppliedSequence = long.MaxValue,
                    Generation = Guid.NewGuid(),
                    LastAttemptAt = DateTime.UtcNow,
                    LastSuccessAt = DateTime.UtcNow,
                    AgeSeconds = long.MaxValue,
                    ConsecutiveFailureCount = int.MaxValue,
                    ErrorCode = new string('c', BranchBoxChannelHealthConsts.MaxErrorCodeLength),
                    ErrorSummary = Text(BranchBoxChannelHealthConsts.MaxErrorSummaryLength),
                    CorrelationId = new string('k', BranchBoxChannelHealthConsts.MaxCorrelationIdLength),
                    PendingCount = int.MaxValue,
                    OldestPendingAgeSeconds = long.MaxValue,
                    DeadLetterCount = int.MaxValue,
                    FullResyncRequired = true
                })
                .ToList()
        };
    }
}
