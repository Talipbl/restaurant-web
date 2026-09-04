using System;

namespace Restaurant.SiteController.Tests;

/// <summary>Testlerin ve test host'unun paylaştığı sabit kutu kimliği.</summary>
public static class SiteControllerTestData
{
    public static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    public static readonly Guid OrganizationUnitId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
}
