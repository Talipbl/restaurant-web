using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.CostReportDtos
{
    public class GetCostTrendDto
    {
        [Required]
        public DateTime FromDate { get; set; }

        [Required]
        public DateTime ToDate { get; set; }
    }
}
