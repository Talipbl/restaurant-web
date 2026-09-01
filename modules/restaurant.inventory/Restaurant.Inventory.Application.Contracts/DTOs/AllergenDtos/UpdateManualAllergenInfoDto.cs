using System.Collections.Generic;

namespace Restaurant.Inventory.Dtos.AllergenDtos
{
    /// <summary>Bir ürüne elle eklenen alerjen ve çapraz bulaşma uyarısı.</summary>
    public class UpdateManualAllergenInfoDto
    {
        public List<string> AllergenNames { get; set; } = new();

        public string? CrossContaminationNote { get; set; }
    }
}
