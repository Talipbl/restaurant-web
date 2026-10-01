using System;

namespace Restaurant.Recipes
{
    /// <summary>
    /// Reçetenin geçerli olduğu tek bir şube. Recipe.OrganizationUnits koleksiyonu boşsa
    /// reçete tenant geneli (tüm şubelerde) geçerlidir; dolu ise yalnızca listelenen şubelerde
    /// geçerlidir (bkz. Recipe.IsTenantWide / Recipe.IsAvailableIn).
    /// </summary>
    public class RecipeOrganizationUnit
    {
        public Guid Id { get; private set; }

        public Guid OrganizationUnitId { get; private set; }

        private RecipeOrganizationUnit() { }

        public RecipeOrganizationUnit(Guid id, Guid organizationUnitId)
        {
            Id = id;
            OrganizationUnitId = organizationUnitId;
        }
    }
}
