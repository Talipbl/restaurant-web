using Microsoft.AspNetCore.Mvc;
using Restaurant.Order.DTOs;

namespace Restaurant.Order.Web.Pages.Orders;

public class IndexModel : OrderPageModel
{
    [BindProperty]
    public CreateOrderDto NewOrder { get; set; } = new();
}
