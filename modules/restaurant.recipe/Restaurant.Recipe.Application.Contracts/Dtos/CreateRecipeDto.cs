using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Recipes.Dtos
{
    public class CreateRecipeDto
    {
        [Required]
        public Guid ProductId { get; set; }

        public string Name { get; set; }

        public string Description { get; set; }

        [Required]
        [Range(0.01, double.MaxValue)]
        public decimal PortionSize { get; set; }

        [Required]
        [StringLength(20)]
        public string PortionUnit { get; set; } = "pcs";

        [Required]
        [MinLength(1)]
        public List<CreateRecipeItemDto> Items { get; set; }

        public List<Guid> SubrecipeIds { get; set; }

        /// <summary>
        /// Null bırakılırsa reçete tenant genelinde oluşturulur (tüm şubeler kullanabilir).
        /// Belirli bir OrganizationUnitId verilirse reçete yalnızca o şubeye özel olur.
        /// </summary>
        public Guid? OrganizationUnitId { get; set; }
    }
}
