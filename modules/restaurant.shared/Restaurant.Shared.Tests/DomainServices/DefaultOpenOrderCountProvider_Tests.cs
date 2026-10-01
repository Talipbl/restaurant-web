using System;
using System.Threading.Tasks;
using Restaurant.Shared.Organizations;
using Shouldly;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>bkz. REST-264 - IOpenOrderCountProvider sınıf üstü açıklaması: Order.Application
/// yüklenmediği (bugün gerçekleşmeyen ama mimari olarak ele alınması gereken) durumda devreye giren
/// güvenli varsayılanın "açık adisyon yok" (0) döndürdüğünü doğrudan doğrular - saf bir birim testi,
/// DI/entegrasyon gerektirmez.</summary>
public class DefaultOpenOrderCountProvider_Tests
{
    [Fact]
    public async Task GetOpenOrderCountAsync_Should_Always_Return_Zero()
    {
        var provider = new DefaultOpenOrderCountProvider();

        var count = await provider.GetOpenOrderCountAsync(Guid.NewGuid());

        count.ShouldBe(0);
    }
}
