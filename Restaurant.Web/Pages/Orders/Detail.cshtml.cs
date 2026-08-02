using System;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Order.Dtos;

namespace Restaurant.Order.Web.Pages.Orders;

public class DetailModel : OrderPageModel
{
    [BindProperty(SupportsGet = true)]
    public Guid Id { get; set; }

    [BindProperty]
    public AddOrderLineDto NewLine { get; set; } = new();
}
