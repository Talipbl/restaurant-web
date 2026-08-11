namespace Restaurant.Recipes.Dtos
{
    /// <summary>bkz. REST-177 - null = canlı (güncel) içerik.</summary>
    public class CompareRecipeVersionsDto
    {
        public int? FromVersionNumber { get; set; }
        public int? ToVersionNumber { get; set; }
    }
}
