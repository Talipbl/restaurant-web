namespace Restaurant.Recipes.Dtos
{
    /// <summary>Null = canlı (güncel) içerik.</summary>
    public class CompareRecipeVersionsDto
    {
        public int? FromVersionNumber { get; set; }
        public int? ToVersionNumber { get; set; }
    }
}
