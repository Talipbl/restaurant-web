using AutoMapper;
using Restaurant.Recipes.Dtos;
using Restaurant.Recipes.Services;

namespace Restaurant.Recipes.Profiles
{
    public class RecipeApplicationAutoMapperProfile : Profile
    {
        public RecipeApplicationAutoMapperProfile()
        {
            /* ========================================
             * RECIPE MAPPINGS
             * ======================================== */

            // Recipe -> RecipeDto (basit mapping - cross-module data manuel eklenir)
            CreateMap<Recipe, RecipeDto>()
                .ForMember(dest => dest.ProductName, opt => opt.Ignore()) // Manuel set edilecek
                .ForMember(dest => dest.CostPerPortion, opt => opt.Ignore()) // Manuel set edilecek
                .ForMember(dest => dest.Currency, opt => opt.Ignore()) // Manuel set edilecek
                .ForMember(dest => dest.Subrecipes, opt => opt.Ignore()) // Manuel set edilecek
                .ForMember(dest => dest.OrganizationUnitNames, opt => opt.Ignore()); // Manuel set edilecek (cross-module)

            // CreateRecipeDto -> Recipe (entity oluşturma için değil, sadece referans)
            // Not: Entity oluşturma constructor ile yapılır, bu mapping kullanılmayacak

            /* ========================================
             * RECIPE ITEM MAPPINGS
             * ======================================== */

            // RecipeItem -> RecipeItemDto (basit mapping)
            CreateMap<RecipeItem, RecipeItemDto>()
                .ForMember(dest => dest.IngredientName, opt => opt.Ignore()) // Manuel set edilecek
                .ForMember(dest => dest.IngredientCode, opt => opt.Ignore()); // Manuel set edilecek

            /* ========================================
             * COST RESULT MAPPINGS
             * ======================================== */

            // RecipeCostResult -> RecipeCostDto (kısmi)
            CreateMap<RecipeCostResult, RecipeCostDto>()
                .ForMember(dest => dest.RecipeId, opt => opt.Ignore())
                .ForMember(dest => dest.RecipeName, opt => opt.Ignore())
                .ForMember(dest => dest.ProductId, opt => opt.Ignore())
                .ForMember(dest => dest.ProductName, opt => opt.Ignore());

            // RecipeItemCost -> RecipeItemCostDto
            CreateMap<RecipeItemCost, RecipeItemCostDto>();
        }
    }
}
