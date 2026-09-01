namespace Restaurant.Inventory.Dtos.AllergenDtos
{
    /// <summary>1 satış birimi başına besin değerlerini tutar.
    /// Herhangi bir alan null ise ilgili veri eksiktir.</summary>
    public class NutritionInfoDto
    {
        public decimal? Calories { get; set; }
        public decimal? Protein { get; set; }
        public decimal? Fat { get; set; }
        public decimal? Carbs { get; set; }
    }
}
