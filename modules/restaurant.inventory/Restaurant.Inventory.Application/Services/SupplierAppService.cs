using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.DTOs.SupplierDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Permissions;
using Restaurant.Inventory.Repositories;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Services
{
    public class SupplierAppService : AppService, ISupplierAppService
    {
        private readonly ISupplierRepository _supplierRepository;

        public SupplierAppService(
            ISupplierRepository supplierRepository)
        {
            _supplierRepository = supplierRepository;
        }

        public async Task<SupplierDto> GetAsync(Guid id)
        {
            var supplier = await _supplierRepository.GetAsync(id);

            return MapToSupplierDto(supplier);
        }

        public async Task<PagedResultDto<SupplierDto>> GetListAsync(GetSupplierListDto input)
        {
            var totalCount = await _supplierRepository.GetCountAsync(
                isActive: input.IsActive,
                filter: input.Filter,
                title: input.Title,
                code: input.Code,
                identityNumber: input.IdentityNumber);

            var suppliers = await _supplierRepository.GetListAsync(
                isActive: input.IsActive,
                filter: input.Filter,
                title: input.Title,
                code: input.Code,
                identityNumber: input.IdentityNumber,
                sorting: input.Sorting,
                skipCount: input.SkipCount,
                maxResultCount: input.MaxResultCount);

            var dtos = suppliers
                .Select(MapToSupplierDto)
                .ToList();

            return new PagedResultDto<SupplierDto>(
                totalCount,
                dtos
            );
        }

        public async Task<List<SupplierLookupDto>> GetLookupAsync()
        {
            var suppliers = await _supplierRepository.GetActiveListAsync();

            return ObjectMapper.Map<
                List<Supplier>,
                List<SupplierLookupDto>
            >(suppliers);
        }

        [Authorize(Policy = InventoryPermissions.Suppliers.Create)]
        public async Task<SupplierDto> CreateAsync(CreateSupplierDto input)
        {
            /* =========================
             * UNIQUE CONTROLS
             * ========================= */

            if (await _supplierRepository.AnyAsync(x =>
                    x.Code == input.Code))
            {
                throw new BusinessException(InventoryErrorCodes.DuplicateSupplierCode)
                    .WithData("Code", input.Code);
            }

            if (await _supplierRepository.AnyAsync(x =>
                    x.IdentityNumber == input.IdentityNumber))
            {
                throw new BusinessException(InventoryErrorCodes.DuplicateSupplierVknTckn)
                    .WithData("IdentityNumber", input.IdentityNumber);
            }

            /* =========================
             * CREATE ENTITY
             * ========================= */

            var supplier = new Supplier(
                GuidGenerator.Create(),
                input.Title,
                input.IdentityNumber,
                input.Code
            );

            supplier.SetDescription(input.Description);

            await _supplierRepository.InsertAsync(supplier);

            return MapToSupplierDto(supplier);
        }

        [Authorize(Policy = InventoryPermissions.Suppliers.Update)]
        public async Task<SupplierDto> UpdateAsync(Guid id, UpdateSupplierDto input)
        {
            var supplier = await _supplierRepository.GetAsync(id);

            /* =========================
             * UNIQUE CONTROLS
             * ========================= */

            if (await _supplierRepository.AnyAsync(x =>
                    x.Id != id &&
                    x.Code == input.Code))
            {
                throw new BusinessException(InventoryErrorCodes.DuplicateSupplierCode)
                    .WithData("Code", input.Code);
            }

            if (await _supplierRepository.AnyAsync(x =>
                    x.Id != id &&
                    x.IdentityNumber == input.IdentityNumber))
            {
                throw new BusinessException(InventoryErrorCodes.DuplicateSupplierVknTckn)
                    .WithData("IdentityNumber", input.IdentityNumber);
            }

            /* =========================
             * UPDATE
             * ========================= */

            supplier.SetTitle(input.Title);
            supplier.SetCode(input.Code);
            supplier.SetIdentityNumber(input.IdentityNumber);
            supplier.SetDescription(input.Description);

            if (input.IsActive)
            {
                supplier.Activate();
            }
            else
            {
                supplier.Deactivate();
            }

            await _supplierRepository.UpdateAsync(supplier);

            return MapToSupplierDto(supplier);
        }

        [Authorize(Policy = InventoryPermissions.Suppliers.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            await _supplierRepository.DeleteAsync(id);
        }

        [Authorize(Policy = InventoryPermissions.Suppliers.Activate)]
        public async Task<SupplierDto> ActivateAsync(Guid id)
        {
            var supplier = await _supplierRepository.GetAsync(id);

            supplier.Activate();

            await _supplierRepository.UpdateAsync(supplier);

            return MapToSupplierDto(supplier);
        }

        [Authorize(Policy = InventoryPermissions.Suppliers.Deactivate)]
        public async Task<SupplierDto> DeactivateAsync(Guid id)
        {
            var supplier = await _supplierRepository.GetAsync(id);

            supplier.Deactivate();

            await _supplierRepository.UpdateAsync(supplier);

            return MapToSupplierDto(supplier);
        }

        /* ========================================
         * PRIVATE HELPERS
         * ======================================== */

        private SupplierDto MapToSupplierDto(Supplier supplier)
        {
            return ObjectMapper.Map<Supplier, SupplierDto>(supplier);
        }
    }
}
