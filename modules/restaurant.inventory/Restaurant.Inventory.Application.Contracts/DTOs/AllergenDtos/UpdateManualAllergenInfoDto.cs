using System.Collections.Generic;

namespace Restaurant.Inventory.Dtos.AllergenDtos
{
    /// <summary>bkz. REST-179 - ambient şubede bir ürüne elle eklenen alerjen(ler)/çapraz bulaşma uyarısı.</summary>
    public class UpdateManualAllergenInfoDto
    {
        public List<string> AllergenNames { get; set; } = new();

        public string? CrossContaminationNote { get; set; }
    }
}
