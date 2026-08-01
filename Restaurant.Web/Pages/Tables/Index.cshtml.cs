using Microsoft.AspNetCore.Mvc;
using Restaurant.Order.DTOs;

namespace Restaurant.Order.Web.Pages.Tables;

public class IndexModel : OrderPageModel
{
    [BindProperty]
    public CreateTableDto NewTable { get; set; } = new();

    [BindProperty]
    public UpdateTableDto EditingTable { get; set; } = new();
}
