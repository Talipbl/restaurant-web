using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Recipes.Repositories
{
    public interface IRecipeVersionRepository : IRepository<RecipeVersion, Guid>
    {
        /// <summary>Bir reçetenin KAPANMIŞ tüm versiyonları, en yeni (en yüksek VersionNumber) önce.</summary>
        Task<List<RecipeVersion>> GetListByRecipeIdAsync(
            Guid recipeId,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Verilen tarihte geçerli olan KAPANMIŞ versiyonu bulur (ValidFrom &lt;= asOf &lt; ValidTo).
        /// Null dönerse ya o tarihte CANLI (Recipe'in kendisindeki güncel) içerik geçerliydi ya da
        /// asOf reçete daha var olmadan önceydi - çağıran (RecipeAppService.GetVersionAtDateAsync)
        /// bu ikisini Recipe.CreationTime/CurrentVersionValidFrom ile ayırt eder.
        /// </summary>
        Task<RecipeVersion?> FindValidAsync(
            Guid recipeId,
            DateTime asOf,
            CancellationToken cancellationToken = default);

        /// <summary>Belirli bir versiyon numarasını getirir (karşılaştırma ekranı için).</summary>
        Task<RecipeVersion?> FindByVersionNumberAsync(
            Guid recipeId,
            int versionNumber,
            CancellationToken cancellationToken = default);
    }
}
