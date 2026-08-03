using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Dtos.PurchaseOrderDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Permissions;
using Restaurant.Inventory.Repositories;
using Restaurant.Shared;
using Restaurant.Shared.Data;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Users;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Satın alma siparişi (PurchaseOrder) - bkz. REST-143. Durum akışı ve satır bütünlüğü
    /// entity üzerinde (PurchaseOrder.cs) uygulanır; burada yalnızca yetkilendirme, çapraz
    /// entity doğrulama (tedarikçi/malzeme var mı, alış birimi geçerli mi) ve DTO eşleme yapılır.
    /// Tüm repository yazma çağrıları autoSave:true kullanır - Lines, ayrı tabloda tutulan owned
    /// bir koleksiyon olduğundan (bkz. EF config), SaveChanges hemen çalışmazsa aynı işlem
    /// içindeki (ör. testte tek bir WithUnitOfWorkAsync içinde art arda) bir sonraki GetAsync
    /// sorgusu henüz veritabanına yazılmamış satırları göremeyip koleksiyonu boş sanabilir.
    /// </summary>
    public class PurchaseOrderAppService : AppService, IPurchaseOrderAppService
    {
        private readonly IPurchaseOrderRepository _purchaseOrderRepository;
        private readonly ISupplierRepository _supplierRepository;
        private readonly IIngredientDefinitionRepository _definitionRepository;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly ICurrentOrganizationUnit _currentOu;

        public PurchaseOrderAppService(
            IPurchaseOrderRepository purchaseOrderRepository,
            ISupplierRepository supplierRepository,
            IIngredientDefinitionRepository definitionRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            ICurrentOrganizationUnit currentOu)
        {
            _purchaseOrderRepository = purchaseOrderRepository;
            _supplierRepository = supplierRepository;
            _definitionRepository = definitionRepository;
            _organizationUnitRepository = organizationUnitRepository;
            _currentOu = currentOu;
        }

        [Authorize(Policy = ProcurementPermissions.PurchaseOrders.View)]
        public async Task<PurchaseOrderDto> GetAsync(Guid id)
        {
            var order = await _purchaseOrderRepository.GetAsync(id);
            var supplier = await _supplierRepository.GetAsync(order.SupplierId);
            var definitions = await LoadDefinitionsAsync(order.Lines);

            return MapToDto(order, supplier, definitions);
        }

        [Authorize(Policy = ProcurementPermissions.PurchaseOrders.View)]
        public async Task<PagedResultDto<PurchaseOrderDto>> GetListAsync(GetPurchaseOrderListDto input)
        {
            var totalCount = await _purchaseOrderRepository.GetCountAsync(
                supplierId: input.SupplierId,
                status: input.Status,
                filter: input.Filter,
                fromDate: input.FromDate,
                toDate: input.ToDate);

            var orders = await _purchaseOrderRepository.GetListAsync(
                supplierId: input.SupplierId,
                status: input.Status,
                filter: input.Filter,
                fromDate: input.FromDate,
                toDate: input.ToDate,
                sorting: input.Sorting,
                skipCount: input.SkipCount,
                maxResultCount: input.MaxResultCount);

            if (orders.Count == 0)
            {
                return new PagedResultDto<PurchaseOrderDto>(totalCount, new List<PurchaseOrderDto>());
            }

            var supplierIds = orders.Select(o => o.SupplierId).Distinct().ToList();
            var suppliers = (await _supplierRepository.GetListAsync(s => supplierIds.Contains(s.Id)))
                .ToDictionary(s => s.Id);
            var definitions = await LoadDefinitionsAsync(orders.SelectMany(o => o.Lines));

            var dtos = orders
                .Select(o => MapToDto(o, suppliers[o.SupplierId], definitions))
                .ToList();

            return new PagedResultDto<PurchaseOrderDto>(totalCount, dtos);
        }

        [Authorize(Policy = ProcurementPermissions.PurchaseOrders.Create)]
        public async Task<PurchaseOrderDto> CreateAsync(CreatePurchaseOrderDto input)
        {
            if (!_currentOu.Id.HasValue)
            {
                throw new BusinessException(SharedErrorCodes.CurrentNotSelected)
                    .WithData("Header", "X-OrganizationUnitId");
            }

            var supplier = await _supplierRepository.GetAsync(input.SupplierId);

            var orderNumber = await GenerateOrderNumberAsync(_currentOu.Id.Value);

            var order = new PurchaseOrder(
                GuidGenerator.Create(),
                _currentOu.Id.Value,
                input.SupplierId,
                orderNumber,
                input.OrderDate,
                input.Currency,
                input.ExpectedDeliveryDate,
                input.Notes
            );

            await _purchaseOrderRepository.InsertAsync(order, autoSave: true);

            return MapToDto(order, supplier, new Dictionary<Guid, IngredientDefinition>());
        }

        [Authorize(Policy = ProcurementPermissions.PurchaseOrders.Update)]
        public async Task<PurchaseOrderDto> UpdateHeaderAsync(Guid id, UpdatePurchaseOrderHeaderDto input)
        {
            var order = await _purchaseOrderRepository.GetAsync(id);

            order.SetOrderDate(input.OrderDate);
            order.SetExpectedDeliveryDate(input.ExpectedDeliveryDate);
            order.SetCurrency(input.Currency);
            order.SetNotes(input.Notes);

            await _purchaseOrderRepository.UpdateAsync(order, autoSave: true);

            return await BuildDtoAsync(order);
        }

        [Authorize(Policy = ProcurementPermissions.PurchaseOrders.Update)]
        public async Task<PurchaseOrderDto> AddLineAsync(Guid id, AddPurchaseOrderLineDto input)
        {
            var order = await _purchaseOrderRepository.GetAsync(id);
            var definition = await _definitionRepository.GetAsync(input.IngredientDefinitionId);

            ValidatePurchaseUnit(definition, input.PurchaseUnitCode);

            order.AddLine(input.IngredientDefinitionId, input.Quantity, input.PurchaseUnitCode, input.UnitPrice, input.TaxRate);

            await _purchaseOrderRepository.UpdateAsync(order, autoSave: true);

            return await BuildDtoAsync(order);
        }

        [Authorize(Policy = ProcurementPermissions.PurchaseOrders.Update)]
        public async Task<PurchaseOrderDto> UpdateLineAsync(Guid id, int lineId, UpdatePurchaseOrderLineDto input)
        {
            var order = await _purchaseOrderRepository.GetAsync(id);
            var line = GetLineOrThrow(order, lineId);
            var definition = await _definitionRepository.GetAsync(line.IngredientDefinitionId);

            ValidatePurchaseUnit(definition, input.PurchaseUnitCode);

            order.UpdateLine(line, input.Quantity, input.PurchaseUnitCode, input.UnitPrice, input.TaxRate);

            await _purchaseOrderRepository.UpdateAsync(order, autoSave: true);

            return await BuildDtoAsync(order);
        }

        [Authorize(Policy = ProcurementPermissions.PurchaseOrders.Update)]
        public async Task<PurchaseOrderDto> RemoveLineAsync(Guid id, int lineId)
        {
            var order = await _purchaseOrderRepository.GetAsync(id);
            var line = GetLineOrThrow(order, lineId);

            order.RemoveLine(line);

            await _purchaseOrderRepository.UpdateAsync(order, autoSave: true);

            return await BuildDtoAsync(order);
        }

        [Authorize(Policy = ProcurementPermissions.PurchaseOrders.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            var order = await _purchaseOrderRepository.GetAsync(id);

            if (order.Status != PurchaseOrderStatus.Draft)
            {
                throw new BusinessException(InventoryErrorCodes.PurchaseOrderNotEditableInCurrentStatus)
                    .WithData("Status", order.Status);
            }

            await _purchaseOrderRepository.DeleteAsync(order, autoSave: true);
        }

        [Authorize(Policy = ProcurementPermissions.PurchaseOrders.SubmitForApproval)]
        public async Task<PurchaseOrderDto> SubmitForApprovalAsync(Guid id)
        {
            var order = await _purchaseOrderRepository.GetAsync(id);

            order.SubmitForApproval();

            await _purchaseOrderRepository.UpdateAsync(order, autoSave: true);

            return await BuildDtoAsync(order);
        }

        [Authorize(Policy = ProcurementPermissions.PurchaseOrders.Approve)]
        public async Task<PurchaseOrderDto> ApproveAsync(Guid id)
        {
            var order = await _purchaseOrderRepository.GetAsync(id);

            order.Approve(CurrentUser.GetId(), Clock.Now);

            await _purchaseOrderRepository.UpdateAsync(order, autoSave: true);

            return await BuildDtoAsync(order);
        }

        [Authorize(Policy = ProcurementPermissions.PurchaseOrders.RevertToDraft)]
        public async Task<PurchaseOrderDto> RevertToDraftAsync(Guid id)
        {
            var order = await _purchaseOrderRepository.GetAsync(id);

            order.RevertToDraft();

            await _purchaseOrderRepository.UpdateAsync(order, autoSave: true);

            return await BuildDtoAsync(order);
        }

        [Authorize(Policy = ProcurementPermissions.PurchaseOrders.MarkAsSent)]
        public async Task<PurchaseOrderDto> MarkAsSentAsync(Guid id)
        {
            var order = await _purchaseOrderRepository.GetAsync(id);

            order.MarkAsSent();

            await _purchaseOrderRepository.UpdateAsync(order, autoSave: true);

            return await BuildDtoAsync(order);
        }

        [Authorize(Policy = ProcurementPermissions.PurchaseOrders.Close)]
        public async Task<PurchaseOrderDto> CloseAsync(Guid id)
        {
            var order = await _purchaseOrderRepository.GetAsync(id);

            order.Close();

            await _purchaseOrderRepository.UpdateAsync(order, autoSave: true);

            return await BuildDtoAsync(order);
        }

        [Authorize(Policy = ProcurementPermissions.PurchaseOrders.Cancel)]
        public async Task<PurchaseOrderDto> CancelAsync(Guid id)
        {
            var order = await _purchaseOrderRepository.GetAsync(id);

            order.Cancel();

            await _purchaseOrderRepository.UpdateAsync(order, autoSave: true);

            return await BuildDtoAsync(order);
        }

        /* ========================================
         * PRIVATE HELPERS
         * ======================================== */

        private void ValidatePurchaseUnit(IngredientDefinition definition, string purchaseUnitCode)
        {
            var validCodes = definition.GetPurchaseUnits().Select(u => u.Code);

            if (!validCodes.Contains(purchaseUnitCode))
            {
                throw new BusinessException(InventoryErrorCodes.InvalidPurchaseUnitForIngredient)
                    .WithData("PurchaseUnitCode", purchaseUnitCode);
            }
        }

        private static PurchaseOrderLine GetLineOrThrow(PurchaseOrder order, int lineId)
        {
            var line = order.Lines.FirstOrDefault(l => l.Id == lineId);

            if (line == null)
            {
                throw new BusinessException(InventoryErrorCodes.PurchaseOrderLineNotFound);
            }

            return line;
        }

        /// <summary>
        /// Şube + gün bazlı basit sıra numarası. Order modülündeki OrderSequence aggregate'i
        /// (concurrency-retry'li) kadar sağlam değildir, ancak satın alma siparişleri POS
        /// terminallerindeki gibi yüksek eşzamanlılıkla oluşturulmadığından (arka ofis, tek tek
        /// kayıt) bu basitlik kabul edilebilir - gerçek bir çakışma olursa OrderNumber'daki
        /// tenant-benzersiz index bunu yakalar.
        /// </summary>
        private async Task<string> GenerateOrderNumberAsync(Guid organizationUnitId)
        {
            var today = Clock.Now.Date;
            var todaysCount = await _purchaseOrderRepository.GetCountForDateAsync(today);
            var branchCode = await GetBranchCodeAsync(organizationUnitId);

            return $"PO-{branchCode}-{today:yyyyMMdd}-{(todaysCount + 1):D3}";
        }

        private async Task<string> GetBranchCodeAsync(Guid organizationUnitId)
        {
            var organizationUnit = await _organizationUnitRepository.GetAsync(organizationUnitId);
            return OrganizationUnit.GetLastUnitCode(organizationUnit.Code);
        }

        private async Task<PurchaseOrderDto> BuildDtoAsync(PurchaseOrder order)
        {
            var supplier = await _supplierRepository.GetAsync(order.SupplierId);
            var definitions = await LoadDefinitionsAsync(order.Lines);

            return MapToDto(order, supplier, definitions);
        }

        private async Task<Dictionary<Guid, IngredientDefinition>> LoadDefinitionsAsync(IEnumerable<PurchaseOrderLine> lines)
        {
            var definitionIds = lines.Select(l => l.IngredientDefinitionId).Distinct().ToList();

            if (definitionIds.Count == 0)
            {
                return new Dictionary<Guid, IngredientDefinition>();
            }

            var definitions = await _definitionRepository.GetListAsync(d => definitionIds.Contains(d.Id));
            return definitions.ToDictionary(d => d.Id);
        }

        private PurchaseOrderDto MapToDto(PurchaseOrder order, Supplier supplier, Dictionary<Guid, IngredientDefinition> definitions)
        {
            var dto = ObjectMapper.Map<PurchaseOrder, PurchaseOrderDto>(order);

            dto.SupplierTitle = supplier.Title;
            dto.Lines = order.Lines.Select(line =>
            {
                var lineDto = ObjectMapper.Map<PurchaseOrderLine, PurchaseOrderLineDto>(line);

                if (definitions.TryGetValue(line.IngredientDefinitionId, out var definition))
                {
                    lineDto.IngredientName = definition.Name;
                    lineDto.IngredientCode = definition.Code;
                    lineDto.BaseUnitCode = definition.BaseUnit.Code;
                }

                return lineDto;
            }).ToList();

            return dto;
        }
    }
}
