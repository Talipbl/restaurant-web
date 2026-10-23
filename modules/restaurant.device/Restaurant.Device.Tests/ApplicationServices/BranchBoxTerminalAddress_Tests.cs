using Restaurant.Devices.Dtos;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Services;
using Restaurant.Shared.Data;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Timing;
using Xunit;

namespace Restaurant.Devices.Tests.ApplicationServices;

/// <summary>
/// Kutu ekranındaki terminal adresi: kutunun heartbeat'te bildirdiği adres ve port, yönetilen
/// sertifika varsa onun adı; kullanıcının erişemediği şubede hiçbiri.
/// </summary>
public class BranchBoxTerminalAddress_Tests : DevicesIntegrationTestBase
{
    private readonly IBranchBoxAppService _appService;
    private readonly IHostBranchBoxAppService _hostAppService;
    private readonly IOrganizationUnitScopeProvider _scopeProvider;

    public BranchBoxTerminalAddress_Tests()
    {
        _appService = GetRequiredService<IBranchBoxAppService>();
        _hostAppService = GetRequiredService<IHostBranchBoxAppService>();
        _scopeProvider = GetRequiredService<IOrganizationUnitScopeProvider>();
    }

    [Fact]
    public async Task Should_Use_Certificate_Name_When_Managed_Certificate_Exists()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await EnrollAndReportAsync(["192.168.1.50"], 8443);
            await IssueCertificateAsync(box.Id, "b-0123456789ab.box.example.com");
            _scopeProvider.CommitAccessibleOrganizationUnitIds([box.OrganizationUnitId]);

            var dto = await _appService.GetAsync(box.Id);

            dto.TerminalAddresses.ShouldBe(["https://b-0123456789ab.box.example.com:8443/app"]);
        });
    }

    /// <summary>Genel ağ adresi terminal adresi olamaz; özel adresler bildirildiği sırada listelenir.</summary>
    [Fact]
    public async Task Should_List_All_Reported_Addresses_In_Order()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await EnrollAndReportAsync(["192.168.1.50", "8.8.8.8", "10.0.0.5"], 9443);
            _scopeProvider.CommitAccessibleOrganizationUnitIds([box.OrganizationUnitId]);

            var dto = await _appService.GetAsync(box.Id);

            dto.TerminalAddresses.ShouldBe(["https://192.168.1.50:9443/app", "https://10.0.0.5:9443/app"]);
        });
    }

    [Fact]
    public async Task Should_Return_No_Address_When_Box_Never_Reported()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await EnrollAndReportAsync(null, null);
            _scopeProvider.CommitAccessibleOrganizationUnitIds([box.OrganizationUnitId]);

            var dto = await _appService.GetAsync(box.Id);

            dto.TerminalAddresses.ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task Should_Hide_Terminal_Address_For_Inaccessible_Branch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await EnrollAndReportAsync(["192.168.1.50"], 8443);
            _scopeProvider.CommitAccessibleOrganizationUnitIds([Guid.NewGuid()]);

            var dto = await _appService.GetAsync(box.Id);

            dto.TerminalAddresses.ShouldBeEmpty();
        });
    }

    private async Task<BranchBoxDto> EnrollAndReportAsync(List<string>? lanAddresses, int? lanPort)
    {
        var box = await _hostAppService.CreateAsync(new HostCreateBranchBoxDto
        {
            OrganizationUnitId = Guid.NewGuid(),
            Name = "Terminal Adresi Kutusu"
        });
        var token = await _hostAppService.IssueEnrollmentTokenAsync(box.Id);
        var enrolled = await _appService.EnrollAsync(new EnrollBranchBoxDto
        {
            BoxId = box.Id,
            EnrollmentToken = token.Secret
        });

        var result = await _appService.HeartbeatAsync(new BranchBoxHeartbeatDto
        {
            BoxId = box.Id,
            Credential = enrolled.Credential,
            Version = "1.0.0",
            LanAddresses = lanAddresses,
            LanPort = lanPort
        });
        result.Accepted.ShouldBeTrue();

        return box;
    }

    private async Task IssueCertificateAsync(Guid boxId, string hostName)
    {
        var now = GetRequiredService<IClock>().Now;
        var box = await GetRequiredService<IRepository<BranchBox, Guid>>().GetAsync(boxId);
        var certificate = new BranchBoxLanCertificate(Guid.NewGuid(), box, hostName);
        certificate.Submit("csr", "key-1", now);
        certificate.BeginIssue(now, TimeSpan.FromMinutes(15));
        certificate.CompleteIssue("pem", "key-1", "thumbprint", now, now.AddDays(90), now);
        await GetRequiredService<IRepository<BranchBoxLanCertificate, Guid>>().InsertAsync(certificate, autoSave: true);
    }
}
