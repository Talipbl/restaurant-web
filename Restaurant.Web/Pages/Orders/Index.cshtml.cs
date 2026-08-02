using Microsoft.AspNetCore.Mvc;
using Restaurant.Order.Dtos;

namespace Restaurant.Order.Web.Pages.Orders;

public class IndexModel : OrderPageModel
{
    [BindProperty]
    public CreateOrderDto NewOrder { get; set; } = new();
}
