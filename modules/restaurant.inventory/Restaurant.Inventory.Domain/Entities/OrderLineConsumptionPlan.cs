using Restaurant.Shared.Organizations;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Inventory.Entities;

/// <summary>
/// REST-327 sipariş satırı eklenirken dondurulan birim tüketim planı. Reçete, modifier veya
/// kombo daha sonra değişse bile açık satırın stok sonucu geriye dönük değişmez.
/// </summary>
public class OrderLineConsumptionPlan : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
{
    public Guid? TenantId { get; set; }
    public Guid OrganizationUnitId { get; set; }
    public Guid OrderId { get; private set; }
    public int OrderLineId { get; private set; }
    public Guid ProductVariantId { get; private set; }
    public List<OrderLineRecipeBinding> RecipeBindings { get; private set; }
    public List<OrderLineConsumptionRequirement> Requirements { get; private set; }

    protected OrderLineConsumptionPlan()
    {
        RecipeBindings = new();
        Requirements = new();
    }

    public OrderLineConsumptionPlan(
        Guid id,
        Guid organizationUnitId,
        Guid orderId,
        int orderLineId,
        Guid productVariantId,
        IEnumerable<(Guid RecipeId, int VersionNumber)> recipeBindings,
        IEnumerable<(Guid IngredientDefinitionId, decimal Quantity, string UnitCode)> requirements)
        : base(id)
    {
        OrganizationUnitId = organizationUnitId;
        OrderId = orderId;
        OrderLineId = orderLineId;
        ProductVariantId = productVariantId;
        RecipeBindings = recipeBindings
            .Distinct()
            .Select(x => new OrderLineRecipeBinding(Guid.NewGuid(), x.RecipeId, x.VersionNumber))
            .ToList();
        Requirements = requirements
            .Select(x => new OrderLineConsumptionRequirement(
                Guid.NewGuid(), x.IngredientDefinitionId, x.Quantity, x.UnitCode))
            .ToList();
    }
}

[Owned]
public class OrderLineRecipeBinding
{
    public Guid Id { get; private set; }
    public Guid RecipeId { get; private set; }
    public int VersionNumber { get; private set; }

    protected OrderLineRecipeBinding() { }

    internal OrderLineRecipeBinding(Guid id, Guid recipeId, int versionNumber)
    {
        Id = id;
        RecipeId = recipeId;
        VersionNumber = versionNumber;
    }
}

[Owned]
public class OrderLineConsumptionRequirement
{
    public Guid Id { get; private set; }
    public Guid IngredientDefinitionId { get; private set; }
    public decimal Quantity { get; private set; }
    public string UnitCode { get; private set; } = string.Empty;

    protected OrderLineConsumptionRequirement() { }

    internal OrderLineConsumptionRequirement(
        Guid id, Guid ingredientDefinitionId, decimal quantity, string unitCode)
    {
        Id = id;
        IngredientDefinitionId = ingredientDefinitionId;
        Quantity = quantity;
        UnitCode = unitCode;
    }
}
