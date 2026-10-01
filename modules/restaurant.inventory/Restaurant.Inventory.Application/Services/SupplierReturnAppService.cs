using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Dtos.SupplierReturnDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Permissions;
using Restaurant.Inventory.Repositories;
using Restaurant.Recipes.BackgroundJobs;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Restaurant.Shared.Sync;
using Volo.Abp.BackgroundJobs;

namespace Restaurant.Inventory.Services
{
    public class SupplierReturnAppService : AppService, ISupplierReturnAppService
    {
        private readonly ISupplierReturnRepository _supplierReturnRepository;
        private readonly IGoodsReceiptRepository _goodsReceiptRepository;
        private readonly IPurchaseOrderRepository _purchaseOrderRepository;
        private readonly ISupplierRepository _supplierRepository;
        private readonly IIngredientDefinitionRepository _definitionRepository;
        private readonly InventoryManager _inventoryManager;
        private readonly IBackgroundJobManager _backgroundJobManager;
        private readonly IBranchOperationGuard _branchOperationGuard;

        public SupplierReturnAppService(
            ISupplierReturnRepository supplierReturnRepository,
            IGoodsReceiptRepository goodsReceiptRepository,
            IPurchaseOrderRepository purchaseOrderRepository,
            ISupplierRepository supplierRepository,
            IIngredientDefinitionRepository definitionRepository,
            InventoryManager inventoryManager,
            IBackgroundJobManager backgroundJobManager,
            IBranchOperationGuard branchOperationGuard)
        {
            _branchOperationGuard = branchOperationGuard;
            _supplierReturnRepository = supplierReturnRepository;
            _goodsReceiptRepository = goodsReceiptRepository;
            _purchaseOrderRepository = purchaseOrderRepository;
            _supplierRepository = supplierRepository;
            _definitionRepository = definitionRepository;
            _inventoryManager = inventoryManager;
            _backgroundJobManager = backgroundJobManager;
        }

        [Authorize(Policy = ProcurementPermissions.SupplierReturns.View)]
        public async Task<SupplierReturnDto> GetAsync(Guid id)
        {
            var supplierReturn = await _supplierReturnRepository.GetAsync(id);
            var goodsReceipt = await _goodsReceiptRepository.GetAsync(supplierReturn.GoodsReceiptId);
            var supplier = await _supplierRepository.GetAsync(supplierReturn.SupplierId);
            var definitions = await LoadDefinitionsAsync(supplierReturn.Lines);

            return MapToDto(supplierReturn, goodsReceipt, supplier, definitions);
        }

        [Authorize(Policy = ProcurementPermissions.SupplierReturns.View)]
        public async Task<PagedResultDto<SupplierReturnDto>> GetListAsync(GetSupplierReturnListDto input)
        {
            var totalCount = await _supplierReturnRepository.GetCountAsync(
                goodsReceiptId: input.GoodsReceiptId,
                supplierId: input.SupplierId,
                fromDate: input.FromDate,
                toDate: input.ToDate);

            var supplierReturns = await _supplierReturnRepository.GetListAsync(
                goodsReceiptId: input.GoodsReceiptId,
                supplierId: input.SupplierId,
                fromDate: input.FromDate,
                toDate: input.ToDate,
                sorting: input.Sorting,
                skipCount: input.SkipCount,
                maxResultCount: input.MaxResultCount);

            if (supplierReturns.Count == 0)
            {
                return new PagedResultDto<SupplierReturnDto>(totalCount, new List<SupplierReturnDto>());
            }

            var goodsReceiptIds = supplierReturns.Select(x => x.GoodsReceiptId).Distinct().ToList();
            var goodsReceipts = (await _goodsReceiptRepository.GetListAsync(g => goodsReceiptIds.Contains(g.Id)))
                .ToDictionary(g => g.Id);

            var supplierIds = supplierReturns.Select(x => x.SupplierId).Distinct().ToList();
            var suppliers = (await _supplierRepository.GetListAsync(s => supplierIds.Contains(s.Id)))
                .ToDictionary(s => s.Id);

            var definitions = await LoadDefinitionsAsync(supplierReturns.SelectMany(x => x.Lines));

            var dtos = supplierReturns
                .Select(sr => MapToDto(sr, goodsReceipts[sr.GoodsReceiptId], suppliers[sr.SupplierId], definitions))
                .ToList();

            return new PagedResultDto<SupplierReturnDto>(totalCount, dtos);
        }

        [Authorize(Policy = ProcurementPermissions.SupplierReturns.Create)]
        [SyncCommand("CreateSupplierReturn", "SupplierReturn", AggregateIdFromResult = true)]
        public async Task<SupplierReturnDto> CreateAsync(CreateSupplierReturnDto input)
        {
            if (input.Lines.Count == 0)
            {
                throw new BusinessException(InventoryErrorCodes.SupplierReturnMustHaveAtLeastOneLine);
            }

            if (input.Lines.Select(l => l.GoodsReceiptLineId).Distinct().Count() != input.Lines.Count)
            {
                throw new BusinessException(InventoryErrorCodes.DuplicateSupplierReturnLineForGoodsReceiptLine);
            }

            var goodsReceipt = await _goodsReceiptRepository.GetAsync(input.GoodsReceiptId);
            var purchaseOrder = await _purchaseOrderRepository.GetAsync(goodsReceipt.PurchaseOrderId);

            // bkz. REST-321 - iade belgesi şubeye yazılır; stok hareketinden ÖNCE sor.
            await _branchOperationGuard.EnsureBranchWritesAllowedAsync(goodsReceipt.OrganizationUnitId);

            var resolvedLines = new List<(CreateSupplierReturnLineDto Input, GoodsReceiptLine ReceiptLine)>();

            foreach (var lineInput in input.Lines)
            {
                var receiptLine = goodsReceipt.Lines.FirstOrDefault(l => l.Id == lineInput.GoodsReceiptLineId);
                if (receiptLine == null)
                {
                    throw new BusinessException(InventoryErrorCodes.SupplierReturnLineNotFoundOnGoodsReceipt)
                        .WithData("GoodsReceiptLineId", lineInput.GoodsReceiptLineId);
                }

                // Aynı kabul satırına birden fazla iade belgesi yazılabilir;
                // sınır toplam üzerinden kontrol edilir.
                var alreadyReturned = await _supplierReturnRepository.GetReturnedQuantityByGoodsReceiptLineIdAsync(receiptLine.Id);
                if (alreadyReturned + lineInput.Quantity > receiptLine.Quantity)
                {
                    throw new BusinessException(InventoryErrorCodes.SupplierReturnQuantityExceedsReceived)
                        .WithData("GoodsReceiptLineId", receiptLine.Id)
                        .WithData("AlreadyReturned", alreadyReturned)
                        .WithData("RequestedQuantity", lineInput.Quantity)
                        .WithData("ReceivedQuantity", receiptLine.Quantity);
                }

                resolvedLines.Add((lineInput, receiptLine));
            }

            var definitions = await LoadDefinitionsAsync(resolvedLines.Select(x => x.ReceiptLine));

            var supplierReturn = new SupplierReturn(
                ReplayContext.Operation?.AggregateId ?? BranchCommandExecutionContext.Current?.AggregateId ?? GuidGenerator.Create(),
                goodsReceipt.Id,
                purchaseOrder.SupplierId,
                goodsReceipt.OrganizationUnitId,
                input.ReturnDate,
                input.DocumentNumber,
                input.Notes);

            foreach (var (lineInput, receiptLine) in resolvedLines)
            {
                supplierReturn.AddLine(
                    receiptLine.Id,
                    receiptLine.IngredientDefinitionId,
                    lineInput.Quantity,
                    receiptLine.PurchaseUnitCode,
                    receiptLine.UnitPrice,
                    lineInput.ReasonType,
                    lineInput.ReasonNote);
            }

            await _supplierReturnRepository.InsertAsync(supplierReturn, autoSave: true);

            foreach (var (lineInput, receiptLine) in resolvedLines)
            {
                var ingredient = await _inventoryManager.GetOrCreateIngredientAsync(
                    receiptLine.IngredientDefinitionId, goodsReceipt.OrganizationUnitId);

                await _inventoryManager.ReturnStockToSupplierAsync(
                    ingredient.Id,
                    lineInput.Quantity,
                    receiptLine.PurchaseUnitCode,
                    receiptLine.UnitPrice,
                    referenceNumber: supplierReturn.DocumentNumber,
                    notes: L["Note:SupplierReturn", purchaseOrder.OrderNumber].Value);
            }

            await _backgroundJobManager.EnqueueAsync(new RecalculateRecipeCostsJobArgs
            {
                IngredientDefinitionIds = resolvedLines.Select(x => x.ReceiptLine.IngredientDefinitionId).Distinct().ToList()
            });

            var supplier = await _supplierRepository.GetAsync(purchaseOrder.SupplierId);
            return MapToDto(supplierReturn, goodsReceipt, supplier, definitions);
        }

        [Authorize(Policy = ProcurementPermissions.SupplierReturns.View)]
        public async Task<List<SupplierReturnSupplierSummaryDto>> GetSummaryBySupplierAsync(GetSupplierReturnSummaryDto input)
        {
            var supplierReturns = await _supplierReturnRepository.GetListForSummaryAsync(input.FromDate, input.ToDate);

            if (supplierReturns.Count == 0)
            {
                return new List<SupplierReturnSupplierSummaryDto>();
            }

            var supplierIds = supplierReturns.Select(x => x.SupplierId).Distinct().ToList();
            var suppliers = (await _supplierRepository.GetListAsync(s => supplierIds.Contains(s.Id)))
                .ToDictionary(s => s.Id);

            return supplierReturns
                .GroupBy(x => x.SupplierId)
                .Select(g => new SupplierReturnSupplierSummaryDto
                {
                    SupplierId = g.Key,
                    SupplierTitle = suppliers.TryGetValue(g.Key, out var supplier) ? supplier.Title : g.Key.ToString(),
                    ReturnCount = g.Count(),
                    TotalAmount = g.Sum(x => x.TotalAmount)
                })
                .OrderByDescending(x => x.TotalAmount)
                .ToList();
        }

        #region Private Methods

        private async Task<Dictionary<Guid, IngredientDefinition>> LoadDefinitionsAsync(IEnumerable<GoodsReceiptLine> lines)
        {
            var definitionIds = lines.Select(l => l.IngredientDefinitionId).Distinct().ToList();
            return await LoadDefinitionsByIdsAsync(definitionIds);
        }

        private async Task<Dictionary<Guid, IngredientDefinition>> LoadDefinitionsAsync(IEnumerable<SupplierReturnLine> lines)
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

        private SupplierReturnDto MapToDto(
            SupplierReturn supplierReturn,
            GoodsReceipt goodsReceipt,
            Supplier supplier,
            Dictionary<Guid, IngredientDefinition> definitions)
        {
            var dto = ObjectMapper.Map<SupplierReturn, SupplierReturnDto>(supplierReturn);

            dto.GoodsReceiptDocumentNumber = goodsReceipt.DocumentNumber;
            dto.SupplierTitle = supplier.Title;

            dto.Lines = supplierReturn.Lines.Select(line =>
            {
                var lineDto = ObjectMapper.Map<SupplierReturnLine, SupplierReturnLineDto>(line);

                if (definitions.TryGetValue(line.IngredientDefinitionId, out var definition))
                {
                    lineDto.IngredientName = definition.Name;
                    lineDto.IngredientCode = definition.Code;
                }

                return lineDto;
            }).ToList();

            return dto;
        }

        #endregion
    }
}
