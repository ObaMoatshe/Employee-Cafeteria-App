using EmployeeCafeteriaOrderSystem.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using EmployeeCafeteriaOrderSystem.Data;
using Microsoft.EntityFrameworkCore;

namespace EmployeeCafeteriaOrderSystem.Controllers
{
    public class OrdersController : Controller
    {
        
            private readonly CaffDbContext _context;
            private readonly ILogger<OrdersController> _logger;

            public OrdersController(CaffDbContext context, ILogger<OrdersController> logger)
            {
                _context = context;
                _logger = logger;
            }

            
            public async Task<IActionResult> RestaurantMenu(int? id, int? employeeId)
            {
                if (id == null)
                {
                    return NotFound();
                }

                var restaurant = await _context.Restaurants
                    .Include(r => r.MenuItems.Where(m => m.IsAvailable))
                    .FirstOrDefaultAsync(r => r.Id == id && r.IsActive);

                if (restaurant == null)
                {
                    return NotFound();
                }

                
                var cart = GetCartFromSession(id.Value);

                var model = new OrderViewModel
                {
                    RestaurantId = id.Value,
                    EmployeeId = employeeId ?? 0,
                    CartItems = cart
                };

                ViewData["Restaurant"] = restaurant;
                ViewData["Employees"] = await GetEmployeesSelectList();

                
                if (employeeId.HasValue && employeeId > 0)
                {
                    var employee = await _context.Employees.FindAsync(employeeId);
                    if (employee != null)
                    {
                        ViewData["EmployeeBalance"] = employee.Balance;
                        ViewData["EmployeeName"] = employee.Name;
                    }
                }

                return View(model);
            }

            
            [HttpPost]
            [ValidateAntiForgeryToken]
            public IActionResult AddToCart(int menuItemId, int quantity, int restaurantId, int employeeId)
            {
                if (quantity <= 0)
                {
                    TempData["ErrorMessage"] = "Quantity must be at least 1";
                    return RedirectToAction("RestaurantMenu", new { id = restaurantId, employeeId });
                }

                var cart = GetCartFromSession(restaurantId);

                var existingItem = cart.FirstOrDefault(item => item.MenuItemId == menuItemId);
                if (existingItem != null)
                {
                    existingItem.Quantity += quantity;
                }
                else
                {
                   
                    var menuItem = _context.MenuItems
                        .Include(m => m.Restaurant)
                        .FirstOrDefault(m => m.Id == menuItemId);

                    if (menuItem != null)
                    {
                        cart.Add(new CartItemViewModel
                        {
                            MenuItemId = menuItemId,
                            Name = menuItem.Name,
                            Description = menuItem.Description,
                            Price = menuItem.Price,
                            Quantity = quantity,
                            RestaurantId = restaurantId,
                            RestaurantName = menuItem.Restaurant.Name
                        });
                    }
                }

                SaveCartToSession(restaurantId, cart);
                TempData["SuccessMessage"] = "Item added to cart!";

                return RedirectToAction("RestaurantMenu", new { id = restaurantId, employeeId });
            }

            
            [HttpPost]
            [ValidateAntiForgeryToken]
            public IActionResult UpdateCart(int menuItemId, int quantity, int restaurantId, int employeeId)
            {
                var cart = GetCartFromSession(restaurantId);

                var item = cart.FirstOrDefault(item => item.MenuItemId == menuItemId);
                if (item != null)
                {
                    if (quantity <= 0)
                    {
                        cart.Remove(item);
                        TempData["SuccessMessage"] = "Item removed from cart";
                    }
                    else
                    {
                        item.Quantity = quantity;
                        TempData["SuccessMessage"] = "Cart updated";
                    }
                }

                SaveCartToSession(restaurantId, cart);
                return RedirectToAction("RestaurantMenu", new { id = restaurantId, employeeId });
            }

            
            [HttpPost]
            [ValidateAntiForgeryToken]
            public IActionResult ClearCart(int restaurantId, int employeeId)
            {
                ClearCartFromSession(restaurantId);
                TempData["SuccessMessage"] = "Cart cleared";
                return RedirectToAction("RestaurantMenu", new { id = restaurantId, employeeId });
            }

            
            [HttpPost]
            [ValidateAntiForgeryToken]
            public async Task<IActionResult> PlaceOrder(OrderViewModel model)
            {
                if (!ModelState.IsValid)
                {
                    TempData["ErrorMessage"] = "Please fill in all required fields";
                    return RedirectToAction("RestaurantMenu", new { id = model.RestaurantId, employeeId = model.EmployeeId });
                }

                if (model.EmployeeId <= 0)
                {
                    TempData["ErrorMessage"] = "Please select an employee";
                    return RedirectToAction("RestaurantMenu", new { id = model.RestaurantId });
                }

                var cart = GetCartFromSession(model.RestaurantId);
                if (!cart.Any())
                {
                    TempData["ErrorMessage"] = "Your cart is empty";
                    return RedirectToAction("RestaurantMenu", new { id = model.RestaurantId, employeeId = model.EmployeeId });
                }

                model.CartItems = cart;

                await using var transaction = await _context.Database.BeginTransactionAsync();

                try
                {
                    
                    var employee = await _context.Employees.FindAsync(model.EmployeeId);
                    if (employee == null)
                    {
                        TempData["ErrorMessage"] = "Employee not found";
                        return RedirectToAction("RestaurantMenu", new { id = model.RestaurantId });
                    }

                    
                    if (employee.Balance < model.TotalAmount)
                    {
                        TempData["ErrorMessage"] = $"Insufficient balance. Required: R{model.TotalAmount:N2}, Available: R{employee.Balance:N2}";
                        return RedirectToAction("RestaurantMenu", new { id = model.RestaurantId, employeeId = model.EmployeeId });
                    }

                    
                    var menuItemIds = cart.Select(item => item.MenuItemId).ToList();
                    var menuItems = await _context.MenuItems
                        .Where(m => menuItemIds.Contains(m.Id) && m.IsAvailable)
                        .ToDictionaryAsync(m => m.Id);

                    if (menuItems.Count != menuItemIds.Count)
                    {
                        TempData["ErrorMessage"] = "One or more items are no longer available";
                        return RedirectToAction("RestaurantMenu", new { id = model.RestaurantId, employeeId = model.EmployeeId });
                    }

                    
                    employee.Balance -= model.TotalAmount;

                    
                    var order = new Order
                    {
                        EmployeeId = model.EmployeeId,
                        OrderDate = DateTime.Now,
                        TotalAmount = model.TotalAmount,
                        Status = OrderStatus.Pending,
                        DeliveryAddress = model.DeliveryAddress,
                        SpecialInstructions = model.SpecialInstructions,
                        EstimatedDelivery = DateTime.Now.AddMinutes(45) 
                    };

                    _context.Orders.Add(order);
                    await _context.SaveChangesAsync(); 

                    
                    var orderItems = cart.Select(item => new OrderItem
                    {
                        OrderId = order.Id,
                        MenuItemId = item.MenuItemId,
                        Quantity = item.Quantity,
                        UnitPriceAtTimeOfOrder = menuItems[item.MenuItemId].Price
                    }).ToList();

                    _context.OrderItems.AddRange(orderItems);

                    
                    var transactionRecord = new Transaction
                    {
                        EmployeeId = model.EmployeeId,
                        Amount = -model.TotalAmount,
                        TransactionDate = DateTime.Now,
                        TransactionType = TransactionType.Order,
                        NewBalance = employee.Balance,
                        Reference = $"ORDER-{order.Id}"
                    };
                    _context.Transactions.Add(transactionRecord);

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();

                    
                    ClearCartFromSession(model.RestaurantId);

                    _logger.LogInformation($"Order placed successfully. Order ID: {order.Id}, Employee: {employee.EmployeeNumber}, Total: R{model.TotalAmount}");

                    return RedirectToAction("Confirmation", new { id = order.Id });
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    _logger.LogError(ex, "Error placing order");
                    TempData["ErrorMessage"] = "An error occurred while placing your order. Please try again.";
                    return RedirectToAction("RestaurantMenu", new { id = model.RestaurantId, employeeId = model.EmployeeId });
                }
            }

            
            public async Task<IActionResult> OrderHistory(int? employeeId)
            {
                if (!employeeId.HasValue || employeeId <= 0)
                {
                    
                    var allOrders = await _context.Orders
                        .Include(o => o.Employee)
                        .Include(o => o.OrderItems)
                            .ThenInclude(oi => oi.MenuItem)
                        .OrderByDescending(o => o.OrderDate)
                        .ToListAsync();

                    return View(allOrders);
                }

                var orders = await _context.Orders
                    .Include(o => o.Employee)
                    .Include(o => o.OrderItems)
                        .ThenInclude(oi => oi.MenuItem)
                    .Where(o => o.EmployeeId == employeeId)
                    .OrderByDescending(o => o.OrderDate)
                    .ToListAsync();

                ViewData["EmployeeId"] = employeeId;

                
                var employee = await _context.Employees.FindAsync(employeeId);
                if (employee != null)
                {
                    ViewData["EmployeeName"] = employee.Name;
                }

                return View(orders);
            }

            
            public async Task<IActionResult> Confirmation(int? id)
            {
                if (id == null)
                {
                    return NotFound();
                }

                var order = await _context.Orders
                    .Include(o => o.Employee)
                    .Include(o => o.OrderItems)
                        .ThenInclude(oi => oi.MenuItem)
                    .FirstOrDefaultAsync(o => o.Id == id);

                if (order == null)
                {
                    return NotFound();
                }

                return View(order);
            }

            
            public async Task<IActionResult> Cancel(int? id)
            {
                if (id == null)
                {
                    return NotFound();
                }

                var order = await _context.Orders
                    .Include(o => o.Employee)
                    .FirstOrDefaultAsync(o => o.Id == id);

                if (order == null)
                {
                    return NotFound();
                }

                
                if (order.Status != OrderStatus.Pending)
                {
                    TempData["ErrorMessage"] = $"Order cannot be cancelled. Current status: {order.Status}";
                    return RedirectToAction("OrderHistory", new { employeeId = order.EmployeeId });
                }

                await using var transaction = await _context.Database.BeginTransactionAsync();

                try
                {
                    
                    order.Employee.Balance += order.TotalAmount;
                    order.Status = OrderStatus.Cancelled;
                    order.CancelledDate = DateTime.Now;

                    
                    var refundTransaction = new Transaction
                    {
                        EmployeeId = order.EmployeeId,
                        Amount = order.TotalAmount,
                        TransactionDate = DateTime.Now,
                        TransactionType = TransactionType.Refund,
                        NewBalance = order.Employee.Balance,
                        Reference = $"REFUND-ORDER-{order.Id}"
                    };
                    _context.Transactions.Add(refundTransaction);

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();

                    TempData["SuccessMessage"] = $"Order #{order.Id} cancelled successfully. R{order.TotalAmount} has been refunded to your account.";
                    return RedirectToAction("OrderHistory", new { employeeId = order.EmployeeId });
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    _logger.LogError(ex, $"Error cancelling order {id}");
                    TempData["ErrorMessage"] = "An error occurred while cancelling the order.";
                    return RedirectToAction("OrderHistory", new { employeeId = order.EmployeeId });
                }
            }

            
            private List<CartItemViewModel> GetCartFromSession(int restaurantId)
            {
                var cartJson = HttpContext.Session.GetString($"Cart_{restaurantId}");
                if (string.IsNullOrEmpty(cartJson))
                {
                    return new List<CartItemViewModel>();
                }

                return System.Text.Json.JsonSerializer.Deserialize<List<CartItemViewModel>>(cartJson) ?? new List<CartItemViewModel>();
            }

            private void SaveCartToSession(int restaurantId, List<CartItemViewModel> cart)
            {
                var cartJson = System.Text.Json.JsonSerializer.Serialize(cart);
                HttpContext.Session.SetString($"Cart_{restaurantId}", cartJson);
            }

            private void ClearCartFromSession(int restaurantId)
            {
                HttpContext.Session.Remove($"Cart_{restaurantId}");
            }

            private async Task<List<SelectListItem>> GetEmployeesSelectList()
            {
                return await _context.Employees
                    .OrderBy(e => e.Name)
                    .Select(e => new SelectListItem
                    {
                        Value = e.Id.ToString(),
                        Text = $"{e.Name} ({e.EmployeeNumber}) - Balance: R{e.Balance:N2}"
                    })
                    .ToListAsync();
            }
        }
    }
