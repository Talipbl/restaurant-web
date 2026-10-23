using Restaurant.Inventory.EventHandlers;
using Restaurant.Order.Etos;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Inventory.Tests.EventHandlers;

/// <summary>
/// Satış tüketimi her zaman satır eklenirken dondurulmuş plandan yapılır. Ateşleme ya da teslim
/// olayını doğrudan çağıran testler, üretimdeki satır ekleme yolunun yaptığı gibi önce aynı satırların
/// planını ekleme olayıyla dondurur. Bu bir hazırlıktır: plan, olaydaki satırın ürünü ve
/// seçenekleriyle o anki reçeteden üretilir.
/// </summary>
public static class FrozenConsumptionPlanArrange
{
    public static Task FreezePlansAsync(this OrderLineAddedEventHandler handler, OrderLineFiredEto fired) =>
        FreezeAsync(
            handler,
            fired.OrderId,
            fired.OrganizationUnitId,
            fired.Lines.Select(x => (x.OrderLineId, x.ProductVariantId, x.SelectedModifierOptionIds)));

    public static Task FreezePlansAsync(this OrderLineAddedEventHandler handler, OrderLineDeliveredEto delivered) =>
        FreezeAsync(
            handler,
            delivered.OrderId,
            delivered.OrganizationUnitId,
            delivered.Lines.Select(x => (x.OrderLineId, x.ProductVariantId, x.SelectedModifierOptionIds)));

    private static async Task FreezeAsync(
        OrderLineAddedEventHandler handler,
        Guid orderId,
        Guid organizationUnitId,
        IEnumerable<(int OrderLineId, Guid ProductVariantId, List<Guid> SelectedModifierOptionIds)> lines)
    {
        foreach (var line in lines)
        {
            await handler.HandleEventAsync(new OrderLineAddedEto
            {
                OrderId = orderId,
                OrganizationUnitId = organizationUnitId,
                OrderLineId = line.OrderLineId,
                ProductVariantId = line.ProductVariantId,
                SelectedModifierOptionIds = line.SelectedModifierOptionIds.ToList()
            });
        }
    }
}
