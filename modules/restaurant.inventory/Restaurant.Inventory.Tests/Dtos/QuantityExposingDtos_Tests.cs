using Restaurant.Inventory.Dtos.IngredientDtos;
using Restaurant.Inventory.Dtos.OrderSuggestionDtos;
using Restaurant.Inventory.Dtos.ProductionOrderDtos;
using Restaurant.Inventory.Dtos.StockCountDtos;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Restaurant.Inventory.Tests.Dtos
{
    /// <summary>
    /// bkz. REST-211 kabul kriteri - "pinning" testi: stok miktarı taşıyan DTO'ların alan adı+tipi
    /// sabit bir listeye karşı doğrulanır. Biri değişirse veya yeni bir alan eklenirse bu test
    /// KIRILIR ve geliştirici, yeni/değişen alanın da IStockVisibilityGuard üzerinden maskeleme
    /// gerektirip gerektirmediğini BİLİNÇLİ olarak değerlendirmeye zorlanır - REST-211'den önce bu
    /// beş+bir yüzeyin sessizce genişleyip yeni bir sızıntı açması mümkündü.
    /// </summary>
    public class QuantityExposingDtos_Tests
    {
        private static readonly BindingFlags PropertyFlags = BindingFlags.Public | BindingFlags.Instance;

        [Fact]
        public void IngredientDto_Should_Match_Expected_Shape()
        {
            AssertShape<IngredientDto>(new (string, Type)[]
            {
                (nameof(IngredientDto.Id), typeof(Guid)),
                (nameof(IngredientDto.IngredientDefinitionId), typeof(Guid)),
                (nameof(IngredientDto.Name), typeof(string)),
                (nameof(IngredientDto.Code), typeof(string)),
                (nameof(IngredientDto.Description), typeof(string)),
                (nameof(IngredientDto.BaseUnitCode), typeof(string)),
                (nameof(IngredientDto.BaseUnitName), typeof(string)),
                (nameof(IngredientDto.BaseUnitType), typeof(int)),
                (nameof(IngredientDto.CurrentStock), typeof(decimal?)),
                (nameof(IngredientDto.ReorderPoint), typeof(decimal)),
                (nameof(IngredientDto.TargetStockLevel), typeof(decimal?)),
                (nameof(IngredientDto.UnitCost), typeof(decimal)),
                (nameof(IngredientDto.Currency), typeof(string)),
                (nameof(IngredientDto.WastePercentage), typeof(decimal)),
                (nameof(IngredientDto.TotalValue), typeof(decimal?)),
                (nameof(IngredientDto.IsBelowReorderPoint), typeof(bool?)),
                (nameof(IngredientDto.PreferredSupplierId), typeof(Guid?)),
                (nameof(IngredientDto.LeadTimeDays), typeof(int?)),
                (nameof(IngredientDto.IsActive), typeof(bool)),
                (nameof(IngredientDto.OrganizationUnitIds), typeof(List<Guid>)),
                (nameof(IngredientDto.UnitConversions), typeof(List<IngredientUnitConversionDto>)),
                (nameof(IngredientDto.AllergenNames), typeof(List<string>)),
                (nameof(IngredientDto.CaloriesPerBaseUnit), typeof(decimal?)),
                (nameof(IngredientDto.ProteinPerBaseUnit), typeof(decimal?)),
                (nameof(IngredientDto.FatPerBaseUnit), typeof(decimal?)),
                (nameof(IngredientDto.CarbsPerBaseUnit), typeof(decimal?)),
                (nameof(IngredientDto.CreationTime), typeof(DateTime)),
            });
        }

        [Fact]
        public void LowStockIngredientDto_Should_Match_Expected_Shape()
        {
            AssertShape<LowStockIngredientDto>(new (string, Type)[]
            {
                (nameof(LowStockIngredientDto.Id), typeof(Guid)),
                (nameof(LowStockIngredientDto.IngredientDefinitionId), typeof(Guid)),
                (nameof(LowStockIngredientDto.Name), typeof(string)),
                (nameof(LowStockIngredientDto.Code), typeof(string)),
                (nameof(LowStockIngredientDto.BaseUnitCode), typeof(string)),
                (nameof(LowStockIngredientDto.CurrentStock), typeof(decimal)),
                (nameof(LowStockIngredientDto.ReorderPoint), typeof(decimal)),
                (nameof(LowStockIngredientDto.TargetStockLevel), typeof(decimal?)),
                (nameof(LowStockIngredientDto.SuggestedOrderQuantity), typeof(decimal)),
                (nameof(LowStockIngredientDto.PreferredSupplierId), typeof(Guid?)),
                (nameof(LowStockIngredientDto.PreferredSupplierName), typeof(string)),
                (nameof(LowStockIngredientDto.LeadTimeDays), typeof(int?)),
            });
        }

        [Fact]
        public void OrderSuggestionDto_Should_Match_Expected_Shape()
        {
            AssertShape<OrderSuggestionDto>(new (string, Type)[]
            {
                (nameof(OrderSuggestionDto.IngredientDefinitionId), typeof(Guid)),
                (nameof(OrderSuggestionDto.IngredientName), typeof(string)),
                (nameof(OrderSuggestionDto.IngredientCode), typeof(string)),
                (nameof(OrderSuggestionDto.BaseUnitCode), typeof(string)),
                (nameof(OrderSuggestionDto.AllowedPurchaseUnits), typeof(List<OrderSuggestionPurchaseUnitDto>)),
                (nameof(OrderSuggestionDto.CurrentStock), typeof(decimal)),
                (nameof(OrderSuggestionDto.ReorderPoint), typeof(decimal)),
                (nameof(OrderSuggestionDto.TargetStockLevel), typeof(decimal?)),
                (nameof(OrderSuggestionDto.DailyConsumptionRate), typeof(decimal)),
                (nameof(OrderSuggestionDto.LeadTimeDays), typeof(int)),
                (nameof(OrderSuggestionDto.UsedDefaultLeadTime), typeof(bool)),
                (nameof(OrderSuggestionDto.SuggestedBaseQuantity), typeof(decimal)),
                (nameof(OrderSuggestionDto.PurchaseUnitCode), typeof(string)),
                (nameof(OrderSuggestionDto.SuggestedPurchaseQuantity), typeof(decimal)),
                (nameof(OrderSuggestionDto.BaseUnitEquivalentAfterRounding), typeof(decimal)),
                (nameof(OrderSuggestionDto.SupplierId), typeof(Guid?)),
                (nameof(OrderSuggestionDto.SupplierTitle), typeof(string)),
                (nameof(OrderSuggestionDto.UnitPrice), typeof(decimal?)),
                (nameof(OrderSuggestionDto.TaxRate), typeof(decimal?)),
                (nameof(OrderSuggestionDto.Currency), typeof(string)),
                (nameof(OrderSuggestionDto.MinimumOrderQuantity), typeof(decimal?)),
                (nameof(OrderSuggestionDto.SelectionReason), typeof(int)),
            });
        }

        [Fact]
        public void ProductionRequirementDto_Should_Match_Expected_Shape()
        {
            AssertShape<ProductionRequirementDto>(new (string, Type)[]
            {
                (nameof(ProductionRequirementDto.IngredientDefinitionId), typeof(Guid)),
                (nameof(ProductionRequirementDto.IngredientName), typeof(string)),
                (nameof(ProductionRequirementDto.UnitCode), typeof(string)),
                (nameof(ProductionRequirementDto.NetQuantity), typeof(decimal)),
                (nameof(ProductionRequirementDto.WasteRate), typeof(decimal)),
                (nameof(ProductionRequirementDto.GrossQuantity), typeof(decimal)),
                (nameof(ProductionRequirementDto.CurrentStock), typeof(decimal?)),
                (nameof(ProductionRequirementDto.IsStockSufficient), typeof(bool?)),
                (nameof(ProductionRequirementDto.EstimatedUnitCost), typeof(decimal)),
                (nameof(ProductionRequirementDto.EstimatedTotalCost), typeof(decimal)),
            });
        }

        [Fact]
        public void StockCountLineDto_Should_Match_Expected_Shape()
        {
            AssertShape<StockCountLineDto>(new (string, Type)[]
            {
                (nameof(StockCountLineDto.Id), typeof(int)),
                (nameof(StockCountLineDto.IngredientId), typeof(Guid)),
                (nameof(StockCountLineDto.IngredientDefinitionId), typeof(Guid)),
                (nameof(StockCountLineDto.IngredientName), typeof(string)),
                (nameof(StockCountLineDto.IngredientCode), typeof(string)),
                (nameof(StockCountLineDto.BaseUnitCode), typeof(string)),
                (nameof(StockCountLineDto.TheoreticalQuantity), typeof(decimal?)),
                (nameof(StockCountLineDto.CountedAt), typeof(DateTime?)),
                (nameof(StockCountLineDto.ActualQuantity), typeof(decimal?)),
                (nameof(StockCountLineDto.UnitCostAtSnapshot), typeof(decimal)),
                (nameof(StockCountLineDto.DifferenceQuantity), typeof(decimal?)),
                (nameof(StockCountLineDto.DifferenceAmount), typeof(decimal?)),
                (nameof(StockCountLineDto.IsCounted), typeof(bool)),
                (nameof(StockCountLineDto.HasActivitySinceSnapshot), typeof(bool)),
            });
        }

        [Fact]
        public void StockCountDto_Should_Match_Expected_Shape()
        {
            AssertShape<StockCountDto>(new (string, Type)[]
            {
                (nameof(StockCountDto.Id), typeof(Guid)),
                (nameof(StockCountDto.CountNumber), typeof(string)),
                (nameof(StockCountDto.Status), typeof(int)),
                (nameof(StockCountDto.IsFullCount), typeof(bool)),
                (nameof(StockCountDto.SnapshotTime), typeof(DateTime?)),
                (nameof(StockCountDto.Notes), typeof(string)),
                (nameof(StockCountDto.ApprovedByUserId), typeof(Guid?)),
                (nameof(StockCountDto.ApprovedAt), typeof(DateTime?)),
                (nameof(StockCountDto.OrganizationUnitId), typeof(Guid)),
                (nameof(StockCountDto.Lines), typeof(List<StockCountLineDto>)),
                (nameof(StockCountDto.TotalDifferenceAmount), typeof(decimal?)),
                (nameof(StockCountDto.HasAnyActivitySinceSnapshot), typeof(bool)),
                (nameof(StockCountDto.InTransitTransferCount), typeof(int)),
                (nameof(StockCountDto.PendingGoodsReceiptCount), typeof(int)),
                (nameof(StockCountDto.CreationTime), typeof(DateTime)),
            });
        }

        private static void AssertShape<T>((string Name, Type Type)[] expected)
        {
            var actual = typeof(T).GetProperties(PropertyFlags)
                .Select(p => (p.Name, p.PropertyType))
                .OrderBy(p => p.Name, StringComparer.Ordinal)
                .ToList();

            var expectedOrdered = expected
                .OrderBy(p => p.Name, StringComparer.Ordinal)
                .ToList();

            actual.ShouldBe(expectedOrdered);
        }
    }
}
