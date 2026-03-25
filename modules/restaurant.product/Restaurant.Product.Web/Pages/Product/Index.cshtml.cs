using Restaurant.Products.Services;
using System.Threading.Tasks;
using Restaurant.Products.Dtos;
using System.Collections.Generic;
using System.Linq;

namespace Restaurant.Products.Web.Pages.Product;

public class IndexModel : ProductPageModel
{
    public List<ProductDto> Products { get; set; }

    private readonly IProductsAppService _productsAppService;

    public IndexModel(IProductsAppService productsAppService)
    {
        _productsAppService = productsAppService;
    }

    public async Task OnGet()
    {
        var products = await _productsAppService.GetListAsync(new GetProductListInput());
        Products = products.Items.ToList();
    }
}
