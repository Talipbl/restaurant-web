using System;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Tests.Entities;

/// <summary>
/// Satır anahtarı kutuda yazılan satırın bulutta bulunduğu kimliktir: boş olamaz, satırlar arasında
/// tekrar etmez ve satır değişince değişmez.
/// </summary>
public class OrderLineKey_Tests : OrderIntegrationTestBase
{
    private static OrderEntity CreateOrder()
    {
        return new OrderEntity(Guid.NewGuid(), Guid.NewGuid(), "00001-20261009-0001");
    }

    [Fact]
    public void New_line_gets_a_non_empty_key_distinct_from_other_lines()
    {
        var order = CreateOrder();

        var first = order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 10m, taxRate: 0);
        var second = order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 10m, taxRate: 0);

        first.LineKey.ShouldNotBe(Guid.Empty);
        second.LineKey.ShouldNotBe(Guid.Empty);
        second.LineKey.ShouldNotBe(first.LineKey);
    }

    [Fact]
    public void Changing_the_line_does_not_change_its_key()
    {
        var order = CreateOrder();
        var line = order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 10m, taxRate: 0);
        var key = line.LineKey;

        order.UpdateLineQuantity(line, 3);
        order.UpdateLineUnitPrice(line, 12m);
        order.VoidLine(line);

        line.LineKey.ShouldBe(key);
    }

    [Fact]
    public async Task Line_key_is_stored_and_read_back_unchanged()
    {
        var repository = GetRequiredService<IRepository<OrderEntity, Guid>>();
        var order = CreateOrder();
        var key = order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 10m, taxRate: 0).LineKey;

        await WithUnitOfWorkAsync(() => repository.InsertAsync(order, autoSave: true));

        await WithUnitOfWorkAsync(async () =>
        {
            using (GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>())
            {
                var stored = await repository.GetAsync(order.Id);
                stored.Lines.Single().LineKey.ShouldBe(key);
            }
        });
    }
}
