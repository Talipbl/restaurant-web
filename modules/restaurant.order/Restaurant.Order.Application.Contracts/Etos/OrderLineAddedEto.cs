using System;
using System.Collections.Generic;

namespace Restaurant.Order.Etos;

/// <summary>REST-327 tüketim planını siparişle aynı UoW içinde dondurmak için yayımlanır.</summary>
public class OrderLineAddedEto
{
    public Guid OrderId { get; set; }
    public Guid OrganizationUnitId { get; set; }
    public int OrderLineId { get; set; }
    public Guid ProductVariantId { get; set; }
    public List<Guid> SelectedModifierOptionIds { get; set; } = new();
}
