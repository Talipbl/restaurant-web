using System;
using Restaurant.Shared.Enums;
using Restaurant.Shared.MultiTenancy;
using Shouldly;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>bkz. REST-242 - TenantDomain.RecordVerificationAttempt durum geçişleri (pure, entegrasyon gerektirmez).</summary>
public class TenantDomain_RecordVerificationAttempt_Tests
{
    [Fact]
    public void Success_From_Pending_Moves_To_Verified_And_Sets_VerifiedAt()
    {
        var domain = new TenantDomain(Guid.NewGuid(), Guid.NewGuid(), "example.com", "token");
        var checkedAt = DateTime.UtcNow;

        domain.RecordVerificationAttempt(success: true, checkedAt);

        domain.Status.ShouldBe(TenantDomainStatus.Verified);
        domain.VerifiedAt.ShouldBe(checkedAt);
        domain.LastCheckedAt.ShouldBe(checkedAt);
    }

    [Fact]
    public void Failure_From_Pending_Stays_Pending_But_Updates_LastCheckedAt()
    {
        var domain = new TenantDomain(Guid.NewGuid(), Guid.NewGuid(), "example.com", "token");
        var checkedAt = DateTime.UtcNow;

        domain.RecordVerificationAttempt(success: false, checkedAt);

        domain.Status.ShouldBe(TenantDomainStatus.Pending);
        domain.VerifiedAt.ShouldBeNull();
        domain.LastCheckedAt.ShouldBe(checkedAt);
    }

    [Fact]
    public void Failure_From_Verified_Drops_To_Failed()
    {
        var domain = new TenantDomain(Guid.NewGuid(), Guid.NewGuid(), "example.com", "token");
        domain.RecordVerificationAttempt(success: true, DateTime.UtcNow);

        var recheckedAt = DateTime.UtcNow.AddDays(1);
        domain.RecordVerificationAttempt(success: false, recheckedAt);

        domain.Status.ShouldBe(TenantDomainStatus.Failed);
        domain.LastCheckedAt.ShouldBe(recheckedAt);
    }

    [Fact]
    public void Success_From_Failed_Recovers_To_Verified()
    {
        var domain = new TenantDomain(Guid.NewGuid(), Guid.NewGuid(), "example.com", "token");
        domain.RecordVerificationAttempt(success: true, DateTime.UtcNow);
        domain.RecordVerificationAttempt(success: false, DateTime.UtcNow.AddDays(1));

        var retriedAt = DateTime.UtcNow.AddDays(2);
        domain.RecordVerificationAttempt(success: true, retriedAt);

        domain.Status.ShouldBe(TenantDomainStatus.Verified);
        domain.VerifiedAt.ShouldBe(retriedAt);
    }

    [Fact]
    public void Failure_From_Failed_Stays_Failed()
    {
        var domain = new TenantDomain(Guid.NewGuid(), Guid.NewGuid(), "example.com", "token");
        domain.RecordVerificationAttempt(success: true, DateTime.UtcNow);
        domain.RecordVerificationAttempt(success: false, DateTime.UtcNow.AddDays(1));

        var retriedAt = DateTime.UtcNow.AddDays(2);
        domain.RecordVerificationAttempt(success: false, retriedAt);

        domain.Status.ShouldBe(TenantDomainStatus.Failed);
        domain.LastCheckedAt.ShouldBe(retriedAt);
    }

    [Fact]
    public void GetTxtRecordName_Prefixes_With_Underscore_Verify_Label()
    {
        TenantDomainVerificationHelper.GetTxtRecordName("siparis.yildizrestoran.com")
            .ShouldBe("_restaurant-verify.siparis.yildizrestoran.com");
    }
}
