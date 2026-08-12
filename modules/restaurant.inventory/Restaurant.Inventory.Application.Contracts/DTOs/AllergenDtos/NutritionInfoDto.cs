namespace Restaurant.Inventory.Dtos.AllergenDtos
{
    /// <summary>bkz. REST-179 - 1 satış birimi (porsiyon) başına besin değeri. Herhangi bir alan null ise o alan için eksik veri var demektir.</summary>
    public class NutritionInfoDto
    {
        public decimal? Calories { get; set; }
        public decimal? Protein { get; set; }
        public decimal? Fat { get; set; }
        public decimal? Carbs { get; set; }
    }
}
