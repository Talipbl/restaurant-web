using System.Collections.Generic;

namespace Restaurant.Inventory.Dtos.AllergenDtos
{
    /// <summary>bkz. REST-179 - bir ürünün (ambient şubede) türetilen ∪ elle eklenen alerjen bilgisi.</summary>
    public class ProductAllergenInfoDto
    {
        /// <summary>true ise reçete bulunamadı - AllergenNames boş olsa BİLE "alerjen yok" anlamına gelmez (kabul kriteri).</summary>
        public bool IsUnknown { get; set; }

        public List<string> AllergenNames { get; set; } = new();

        public string? CrossContaminationNote { get; set; }

        /// <summary>IsUnknown true ise veya zincirdeki herhangi bir malzemenin nutrisyon verisi eksikse null.</summary>
        public NutritionInfoDto? Nutrition { get; set; }
    }
}
