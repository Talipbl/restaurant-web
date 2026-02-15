using Microsoft.AspNetCore.Mvc;
using Restaurant.Recipe.Dtos;
using Restaurant.Recipe.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Recipe.Controllers
{
    [Area(RecipeRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = RecipeRemoteServiceConsts.RemoteServiceName)]
    [Route("api/recipe")]
    public class RecipeController : AbpController, IRecipeAppService
    {
        private readonly IRecipeAppService _recipeAppService;
        public RecipeController(IRecipeAppService recipeAppService)
        {
            _recipeAppService = recipeAppService;
        }

        [HttpGet]
        [Route("activate/{id}")]
        public Task<RecipeDto> ActivateAsync(Guid id)
        {
            throw new NotImplementedException();
        }

        [HttpGet]
        [Route("calculate-cost/{id}")]
        public Task<RecipeCostDto> CalculateCostAsync(Guid id)
        {
            throw new NotImplementedException();
        }

        [HttpPost]
        public Task<RecipeDto> CreateAsync(CreateRecipeDto input)
        {
            throw new NotImplementedException();
        }

        [HttpGet]
        [Route("deactivate/{id}")]
        public Task<RecipeDto> DeactivateAsync(Guid id)
        {
            throw new NotImplementedException();
        }

        [HttpDelete]
        [Route("{id}")]
        public Task DeleteAsync(Guid id)
        {
            throw new NotImplementedException();
        }

        [HttpGet]
        [Route("{id}")]
        public Task<RecipeDto> GetAsync(Guid id)
        {
            throw new NotImplementedException();
        }

        [HttpGet]
        [Route("list")]
        public Task<PagedResultDto<RecipeDto>> GetListAsync(GetRecipeListDto input)
        {
            throw new NotImplementedException();
        }

        [HttpPut]
        [Route("{id}")]
        public Task<RecipeDto> UpdateAsync(Guid id, UpdateRecipeDto input)
        {
            throw new NotImplementedException();
        }
        
        [HttpPut]
        [Route("update-product-cost/{recipeId}")]
        public Task UpdateProductCostFromRecipeAsync(Guid recipeId)
        {
            throw new NotImplementedException();
        }
    }
}
