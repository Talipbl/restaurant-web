using System;
using System.Collections.Generic;

namespace Restaurant.Recipes.BackgroundJobs
{
    /// <summary>
    /// bkz. REST-179 - iki farklı tetikleyici tek job'ta birleşir: bir ham malzemenin alerjen/
    /// nutrisyon etiketi ELLE değiştiğinde (<see cref="IngredientDefinitionIds"/> - ilk hop
    /// IRecipeRepository.GetListByIngredientDefinitionIdAsync ile bulunur) VEYA bir reçetenin
    /// yapısı değiştiğinde (<see cref="RecipeIds"/> - reçetenin kendisi doğrudan derinlik-0 olarak
    /// kuyruğa girer, çünkü DB'deki hali zaten YENİ yapıyı yansıtıyor).
    /// </summary>
    [Serializable]
    public class RecalculateIngredientAllergenInfoJobArgs
    {
        public List<Guid> IngredientDefinitionIds { get; set; } = new();

        public List<Guid> RecipeIds { get; set; } = new();
    }
}
