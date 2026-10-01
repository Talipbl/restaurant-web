using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    public class ProductVariantPriceDto : EntityDto<Guid>
    {
        public Guid ProductVariantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public string OrganizationUnitName { get; set; }

        /// <summary>
        /// Restaurant.Shared.Enums.SalesChannel enum değeri (InStore=1, Phone=2, OnlinePlatform=3) - null = bu şubede tüm kanallar için geçerli demektir.
        /// </summary>
        public int? SalesChannel { get; set; }

        public decimal Price { get; set; }
    }
}
