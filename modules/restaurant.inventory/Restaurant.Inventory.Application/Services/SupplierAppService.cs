using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.DTOs.SupplierDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Permissions;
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
        private readonly IRepository<Supplier, Guid> _supplierRepository;

        public SupplierAppService(
            IRepository<Supplier, Guid> supplierRepository)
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
            var query = await _supplierRepository.GetQueryableAsync();

            /* =========================
             * FILTERS
             * ========================= */

            if (input.IsActive.HasValue)
            {
                query = query.Where(x => x.IsActive == input.IsActive.Value);
            }

            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                query = query.Where(x =>
                    x.Title.Contains(input.Filter) ||
                    x.Code.Contains(input.Filter) ||
                    x.IdentityNumber.Contains(input.Filter));
            }

            if (!string.IsNullOrWhiteSpace(input.Title))
            {
                query = query.Where(x =>
                    x.Title.Contains(input.Title));
            }

            if (!string.IsNullOrWhiteSpace(input.Code))
            {
                query = query.Where(x =>
                    x.Code.Contains(input.Code));
            }

            if (!string.IsNullOrWhiteSpace(input.IdentityNumber))
            {
                query = query.Where(x =>
                    x.IdentityNumber.Contains(input.IdentityNumber));
            }

            /* =========================
             * COUNT
             * ========================= */

            var totalCount = query.Count();

            /* =========================
             * SORTING
             * ========================= */

            if (!string.IsNullOrWhiteSpace(input.Sorting))
            {
                query = input.Sorting switch
                {
                    "Title" => query.OrderBy(x => x.Title),

                    "Title DESC" => query.OrderByDescending(x => x.Title),

                    "Code" => query.OrderBy(x => x.Code),

                    "Code DESC" => query.OrderByDescending(x => x.Code),

                    "CreationTime" => query.OrderBy(x => x.CreationTime),

                    "CreationTime DESC" => query.OrderByDescending(x => x.CreationTime),

                    _ => query.OrderBy(x => x.Title)
                };
            }
            else
            {
                query = query.OrderBy(x => x.Title);
            }

            /* =========================
             * PAGING
             * ========================= */

            query = query
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount);

            var suppliers = query.ToList();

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
            var query = await _supplierRepository.GetQueryableAsync();

            var suppliers = query
                .Where(x => x.IsActive)
                .OrderBy(x => x.Title)
                .ToList();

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
                throw new BusinessException(
                    code: "Inventory:DuplicateSupplierCode",
                    message: $"Supplier code '{input.Code}' already exists"
                );
            }

            if (await _supplierRepository.AnyAsync(x =>
                    x.IdentityNumber == input.IdentityNumber))
            {
                throw new BusinessException(
                    code: "Inventory:DuplicateSupplierVknTckn",
                    message: $"Supplier VKN/TCKN '{input.IdentityNumber}' already exists"
                );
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
                throw new BusinessException(
                    code: "Inventory:DuplicateSupplierCode",
                    message: $"Supplier code '{input.Code}' already exists"
                );
            }

            if (await _supplierRepository.AnyAsync(x =>
                    x.Id != id &&
                    x.IdentityNumber == input.IdentityNumber))
            {
                throw new BusinessException(
                    code: "Inventory:DuplicateSupplierVknTckn",
                    message: $"Supplier VKN/TCKN '{input.IdentityNumber}' already exists"
                );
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
