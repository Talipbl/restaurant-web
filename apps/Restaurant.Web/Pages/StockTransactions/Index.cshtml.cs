using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Inventory.Dtos.IngredientDtos;
using Restaurant.Inventory.Dtos.StockTransactionDtos;
using Restaurant.Inventory.Services;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Restaurant.Inventory.Web.Pages.StockTransactions;

public class IndexModel : InventoryPageModel
{
    /// <summary>Filtre dropdown'ı için - yalnızca bu şubede stoklu (transaction'ı olabilecek) malzemeler.</summary>
    public List<IngredientLookupDto> Ingredients { get; set; } = new();

    /// <summary>
    /// "Yeni hareket" modalı için - tenant geneli TÜM malzeme tanımları (bkz. Madde 4).
    /// Şubede henüz stoklanmamış bir tanım seçilirse, hareket kaydedilirken stok otomatik açılır.
    /// </summary>
    public List<IngredientDefinitionLookupDto> IngredientDefinitions { get; set; } = new();

    public List<SelectListItem> TypeItems { get; } = new()
    {
        new SelectListItem("Alış", "1"),
        new SelectListItem("Satış", "2"),
        new SelectListItem("Düzeltme", "3"),
        new SelectListItem("Fire", "4"),
        new SelectListItem("İade", "5")
    };

    /// <summary>
    /// Geçmiş filtresi için - Transfer (bkz. REST-170) burada bilerek TypeItems'a değil ayrı bir
    /// listeye eklendi: bu ekrandan serbest bir Transfer fişi kesilemez (yalnızca StockTransferAppService
    /// üzerinden oluşur), ama geçmişte Transfer tipini FİLTRELEYEBİLMEK gerekir.
    /// </summary>
    public List<SelectListItem> FilterTypeItems { get; } = new()
    {
        new SelectListItem("Alış", "1"),
        new SelectListItem("Satış", "2"),
        new SelectListItem("Düzeltme", "3"),
        new SelectListItem("Fire", "4"),
        new SelectListItem("İade", "5"),
        new SelectListItem("Transfer", "6")
    };

    public List<SelectListItem> UnitItems { get; } = new()
    {
        new SelectListItem("Kilogram (kg)", "kg"),
        new SelectListItem("Gram (g)", "g"),
        new SelectListItem("Litre (lt)", "lt"),
        new SelectListItem("Mililitre (ml)", "ml"),
        new SelectListItem("Adet (pcs)", "pcs")
    };

    [BindProperty]
    public CreateStockTransactionDto NewTransaction { get; set; } = new();

    private readonly IIngredientAppService _ingredientAppService;

    public IndexModel(IIngredientAppService ingredientAppService)
    {
        _ingredientAppService = ingredientAppService;
    }

    public async Task OnGetAsync()
    {
        Ingredients = await _ingredientAppService.GetLookupAsync();
        IngredientDefinitions = await _ingredientAppService.GetDefinitionLookupAsync();
    }
}
