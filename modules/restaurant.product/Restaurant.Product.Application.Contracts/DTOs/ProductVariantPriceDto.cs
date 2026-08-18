using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    /// <summary>bkz. REST-180 - bir varyantın belirli bir şube+kanal (SalesChannel=null ise şubedeki tüm kanallar) kombinasyonundaki fiyat override'ı.</summary>
    public class ProductVariantPriceDto : EntityDto<Guid>
    {
        public Guid ProductVariantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        /// <summary>Cross-module (Restaurant.Shared.Organizations) - gösterim için.</summary>
        public string OrganizationUnitName { get; set; }

        /// <summary>
        /// Restaurant.Shared.Enums.SalesChannel enum değeri (InStore=1, Phone=2, OnlinePlatform=3) -
        /// null = bu şubede tüm kanallar için geçerli. OrderDto.ServiceType ile AYNI desen (Contracts
        /// katmanı Restaurant.Shared.Domain.Shared'a bağımlı değil - int olarak taşınır).
        /// </summary>
        public int? SalesChannel { get; set; }

        public decimal Price { get; set; }
    }
}
