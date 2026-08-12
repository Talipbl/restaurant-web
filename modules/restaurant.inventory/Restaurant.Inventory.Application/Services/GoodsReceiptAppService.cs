using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Dtos.GoodsReceiptDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Permissions;
using Restaurant.Inventory.Repositories;
using Restaurant.Inventory.Settings;
using Restaurant.Recipes.BackgroundJobs;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.Settings;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Mal kabul (bkz. REST-144/157/158). CreateAsync tek işlemde: belgeyi oluşturur, sipariş
    /// satırlarının ReceivedQuantity'sini günceller (kısmi kabul takibi), tüm satırlar
    /// tamamlandıysa siparişi otomatik kapatır ve InventoryManager.AddStockAsync üzerinden her
    /// satır için stok/maliyet günceller. Belge oluşturulduktan sonra DEĞİŞTİRİLEMEZ - GoodsReceipt
    /// entity'sinde olduğu gibi, StockTransaction'a benzer bir geçmiş kaydıdır.
    /// </summary>
    public class GoodsReceiptAppService : AppService, IGoodsReceiptAppService
    {
        private readonly IGoodsReceiptRepository _goodsReceiptRepository;
        private readonly IPurchaseOrderRepository _purchaseOrderRepository;
        private readonly ISupplierRepository _supplierRepository;
        private readonly IIngredientDefinitionRepository _definitionRepository;
        private readonly InventoryManager _inventoryManager;
        private readonly IBackgroundJobManager _backgroundJobManager;

        public GoodsReceiptAppService(
            IGoodsReceiptRepository goodsReceiptRepository,
            IPurchaseOrderRepository purchaseOrderRepository,
            ISupplierRepository supplierRepository,
            IIngredientDefinitionRepository definitionRepository,
            InventoryManager inventoryManager,
            IBackgroundJobManager backgroundJobManager)
        {
            _goodsReceiptRepository = goodsReceiptRepository;
            _purchaseOrderRepository = purchaseOrderRepository;
            _supplierRepository = supplierRepository;
            _definitionRepository = definitionRepository;
            _inventoryManager = inventoryManager;
            _backgroundJobManager = backgroundJobManager;
        }

        [Authorize(Policy = ProcurementPermissions.GoodsReceipts.View)]
        public async Task<GoodsReceiptDto> GetAsync(Guid id)
        {
            var goodsReceipt = await _goodsReceiptRepository.GetAsync(id);
            var purchaseOrder = await _purchaseOrderRepository.GetAsync(goodsReceipt.PurchaseOrderId);
            var supplier = await _supplierRepository.GetAsync(purchaseOrder.SupplierId);
            var definitions = await LoadDefinitionsAsync(goodsReceipt.Lines);
            var threshold = await SettingProvider.GetAsync<decimal>(InventorySettings.PriceDeviationWarningThreshold);

            return await MapToDtoAsync(goodsReceipt, purchaseOrder, supplier, definitions, threshold);
        }

        [Authorize(Policy = ProcurementPermissions.GoodsReceipts.View)]
        public async Task<PagedResultDto<GoodsReceiptDto>> GetListAsync(GetGoodsReceiptListDto input)
        {
            var totalCount = await _goodsReceiptRepository.GetCountAsync(
                purchaseOrderId: input.PurchaseOrderId,
                fromDate: input.FromDate,
                toDate: input.ToDate);

            var goodsReceipts = await _goodsReceiptRepository.GetListAsync(
                purchaseOrderId: input.PurchaseOrderId,
                fromDate: input.FromDate,
                toDate: input.ToDate,
                sorting: input.Sorting,
                skipCount: input.SkipCount,
                maxResultCount: input.MaxResultCount);

            if (goodsReceipts.Count == 0)
            {
                return new PagedResultDto<GoodsReceiptDto>(totalCount, new List<GoodsReceiptDto>());
            }

            var threshold = await SettingProvider.GetAsync<decimal>(InventorySettings.PriceDeviationWarningThreshold);

            var purchaseOrderIds = goodsReceipts.Select(g => g.PurchaseOrderId).Distinct().ToList();
            var purchaseOrders = (await _purchaseOrderRepository.GetListAsync(o => purchaseOrderIds.Contains(o.Id)))
                .ToDictionary(o => o.Id);

            var supplierIds = purchaseOrders.Values.Select(o => o.SupplierId).Distinct().ToList();
            var suppliers = (await _supplierRepository.GetListAsync(s => supplierIds.Contains(s.Id)))
                .ToDictionary(s => s.Id);

            var definitions = await LoadDefinitionsAsync(goodsReceipts.SelectMany(g => g.Lines));

            var dtos = new List<GoodsReceiptDto>();
            foreach (var goodsReceipt in goodsReceipts)
            {
                var purchaseOrder = purchaseOrders[goodsReceipt.PurchaseOrderId];
                var supplier = suppliers[purchaseOrder.SupplierId];
                dtos.Add(await MapToDtoAsync(goodsReceipt, purchaseOrder, supplier, definitions, threshold));
            }

            return new PagedResultDto<GoodsReceiptDto>(totalCount, dtos);
        }

        [Authorize(Policy = ProcurementPermissions.GoodsReceipts.Create)]
        public async Task<GoodsReceiptDto> CreateAsync(CreateGoodsReceiptDto input)
        {
            if (input.Lines.Count == 0)
            {
                throw new BusinessException(InventoryErrorCodes.GoodsReceiptMustHaveAtLeastOneLine);
            }

            if (input.Lines.Select(l => l.PurchaseOrderLineId).Distinct().Count() != input.Lines.Count)
            {
                throw new BusinessException(InventoryErrorCodes.DuplicateGoodsReceiptLineForPurchaseOrderLine);
            }

            var purchaseOrder = await _purchaseOrderRepository.GetAsync(input.PurchaseOrderId);

            if (purchaseOrder.Status != PurchaseOrderStatus.Sent)
            {
                throw new BusinessException(InventoryErrorCodes.PurchaseOrderNotInReceivableStatus)
                    .WithData("Status", purchaseOrder.Status);
            }

            var resolvedLines = input.Lines
                .Select(lineInput =>
                {
                    var poLine = purchaseOrder.Lines.FirstOrDefault(l => l.Id == lineInput.PurchaseOrderLineId);
                    if (poLine == null)
                    {
                        throw new BusinessException(InventoryErrorCodes.GoodsReceiptLineNotFoundOnPurchaseOrder)
                            .WithData("PurchaseOrderLineId", lineInput.PurchaseOrderLineId);
                    }

                    var isOverReceipt = poLine.ReceivedQuantity + lineInput.Quantity > poLine.Quantity;

                    return (Input: lineInput, PoLine: poLine, IsOverReceipt: isOverReceipt);
                })
                .ToList();

            var definitions = await LoadDefinitionsAsync(resolvedLines.Select(x => x.PoLine));
            var threshold = await SettingProvider.GetAsync<decimal>(InventorySettings.PriceDeviationWarningThreshold);

            var goodsReceipt = new GoodsReceipt(
                GuidGenerator.Create(),
                purchaseOrder.Id,
                purchaseOrder.OrganizationUnitId,
                input.ReceiptDate,
                input.DocumentNumber,
                input.Notes);

            foreach (var (lineInput, poLine, isOverReceipt) in resolvedLines)
            {
                goodsReceipt.AddLine(
                    poLine.Id,
                    poLine.IngredientDefinitionId,
                    lineInput.Quantity,
                    poLine.PurchaseUnitCode,
                    lineInput.UnitPrice,
                    lineInput.TaxRate,
                    isOverReceipt,
                    poLine.UnitPrice,
                    lineInput.BatchNumber,
                    lineInput.ExpirationDate);

                purchaseOrder.RegisterGoodsReceiptLine(poLine.Id, lineInput.Quantity);
            }

            purchaseOrder.CloseIfFullyReceived();

            await _goodsReceiptRepository.InsertAsync(goodsReceipt, autoSave: true);
            await _purchaseOrderRepository.UpdateAsync(purchaseOrder, autoSave: true);

            // Stok/maliyet güncellemesi belge kaydedildikten SONRA yapılır - AddStockAsync kendi
            // içinde ayrı bir concurrency-retry/autoSave döngüsü çalıştırır (bkz. InventoryManager);
            // GoodsReceipt/PurchaseOrder yazımıyla aynı DB transaction'ında olmasına gerek yok,
            // StockTransactionAppService de aynı şekilde çalışır.
            foreach (var (lineInput, poLine, _) in resolvedLines)
            {
                var ingredient = await _inventoryManager.GetOrCreateIngredientAsync(
                    poLine.IngredientDefinitionId, purchaseOrder.OrganizationUnitId);

                // REST-197/2: AddStockAsync'in unitCost parametresi artık quantity ile AYNI unitCode'a
                // göredir (base unit'e çevrimi metodun kendisi yapar) - burada elle normalize etmeye
                // gerek yok, fatura fiyatı (alış birimi başına) doğrudan geçilir.
                await _inventoryManager.AddStockAsync(
                    ingredient.Id,
                    lineInput.Quantity,
                    poLine.PurchaseUnitCode,
                    StockTransactionType.Purchase,
                    lineInput.UnitPrice,
                    referenceNumber: goodsReceipt.DocumentNumber,
                    notes: L["Note:GoodsReceipt", purchaseOrder.OrderNumber].Value,
                    batchNumber: lineInput.BatchNumber,
                    expirationDate: lineInput.ExpirationDate);
            }

            // bkz. REST-178: irsaliyedeki TÜM satırların malzeme tanımları TEK bir job'ta kuyruğa
            // bırakılır (gerçekten maliyet değişmemiş olsa bile - yeniden hesap idempotent/ucuz) -
            // kullanıcı isteğini bloklamaz.
            await _backgroundJobManager.EnqueueAsync<RecalculateRecipeCostsJobArgs>(new RecalculateRecipeCostsJobArgs
            {
                IngredientDefinitionIds = resolvedLines.Select(x => x.PoLine.IngredientDefinitionId).Distinct().ToList()
            });

            var supplier = await _supplierRepository.GetAsync(purchaseOrder.SupplierId);
            return await MapToDtoAsync(goodsReceipt, purchaseOrder, supplier, definitions, threshold);
        }

        /* ========================================
         * PRIVATE HELPERS
         * ======================================== */

        private async Task<Dictionary<Guid, IngredientDefinition>> LoadDefinitionsAsync(IEnumerable<PurchaseOrderLine> lines)
        {
            var definitionIds = lines.Select(l => l.IngredientDefinitionId).Distinct().ToList();
            return await LoadDefinitionsByIdsAsync(definitionIds);
        }

        private async Task<Dictionary<Guid, IngredientDefinition>> LoadDefinitionsAsync(IEnumerable<GoodsReceiptLine> lines)
        {
            var definitionIds = lines.Select(l => l.IngredientDefinitionId).Distinct().ToList();
            return await LoadDefinitionsByIdsAsync(definitionIds);
        }

        private async Task<Dictionary<Guid, IngredientDefinition>> LoadDefinitionsByIdsAsync(List<Guid> definitionIds)
        {
            if (definitionIds.Count == 0)
            {
                return new Dictionary<Guid, IngredientDefinition>();
            }

            var definitions = await _definitionRepository.GetListAsync(d => definitionIds.Contains(d.Id));
            return definitions.ToDictionary(d => d.Id);
        }

        private Task<GoodsReceiptDto> MapToDtoAsync(
            GoodsReceipt goodsReceipt,
            PurchaseOrder purchaseOrder,
            Supplier supplier,
            Dictionary<Guid, IngredientDefinition> definitions,
            decimal priceDeviationThreshold)
        {
            var dto = ObjectMapper.Map<GoodsReceipt, GoodsReceiptDto>(goodsReceipt);

            dto.PurchaseOrderNumber = purchaseOrder.OrderNumber;
            dto.SupplierId = purchaseOrder.SupplierId;
            dto.SupplierTitle = supplier.Title;
            dto.Currency = purchaseOrder.Currency;

            dto.Lines = goodsReceipt.Lines.Select(line =>
            {
                var lineDto = ObjectMapper.Map<GoodsReceiptLine, GoodsReceiptLineDto>(line);

                if (definitions.TryGetValue(line.IngredientDefinitionId, out var definition))
                {
                    lineDto.IngredientName = definition.Name;
                    lineDto.IngredientCode = definition.Code;
                }

                return lineDto;
            }).ToList();

            var warnings = new List<string>();

            if (dto.Lines.Any(l => l.IsOverReceipt))
            {
                warnings.Add(L["OverReceiptWarning"]);
            }

            if (dto.Lines.Any(l => l.PriceDeviationPercent.HasValue && Math.Abs(l.PriceDeviationPercent.Value) > priceDeviationThreshold))
            {
                warnings.Add(L["PriceDeviationWarning"]);
            }

            dto.Warnings = warnings;

            return Task.FromResult(dto);
        }
    }
}
