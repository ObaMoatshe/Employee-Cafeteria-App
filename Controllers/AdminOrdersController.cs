using EmployeeCafeteriaOrderSystem.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using EmployeeCafeteriaOrderSystem.Data;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace EmployeeCafeteriaOrderSystem.Controllers
{
    public class AdminOrdersController : Controller
    {
        private readonly CaffDbContext _context;
        private readonly ILogger<AdminOrdersController> _logger;

        public AdminOrdersController(CaffDbContext context, ILogger<AdminOrdersController> logger)
        {   
            _context = context;
            _logger = logger;
        }

        
        public async Task<IActionResult> Index(string? status)
        {
            var query = _context.Orders
                .Include(o => o.Employee)
                .Include(o => o.OrderItems)
                    .ThenInclude(oi => oi.MenuItem)
                .AsQueryable();

            if (!string.IsNullOrEmpty(status))
            {
                if (Enum.TryParse<OrderStatus>(status, out var statusEnum))
                {
                    query = query.Where(o => o.Status == statusEnum);
                }
            }

            var orders = await query
                .OrderByDescending(o => o.OrderDate)
                .ToListAsync();

            ViewData["CurrentStatus"] = status;
            ViewData["StatusList"] = Enum.GetValues<OrderStatus>()
                .Select(s => new SelectListItem
                {
                    Value = s.ToString(),
                    Text = s.ToString(),
                    Selected = s.ToString() == status
                })
                .ToList();

            return View(orders);
        }

        
        public async Task<IActionResult> Details(int? id)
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

        
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStatus(int id, OrderStatus status)
        {
            var order = await _context.Orders.FindAsync(id);
            if (order == null)
            {
                return NotFound();
            }

            var oldStatus = order.Status;
            order.Status = status;

            
            switch (status)
            {
                case OrderStatus.Delivering:
                    order.EstimatedDelivery = DateTime.Now.AddMinutes(30);
                    break;
                case OrderStatus.Delivered:
                    order.DeliveredDate = DateTime.Now;
                    break;
            }

            await _context.SaveChangesAsync();

            _logger.LogInformation($"Order {id} status updated from {oldStatus} to {status}");
            TempData["SuccessMessage"] = $"Order #{id} status updated to {status}";

            return RedirectToAction(nameof(Index));
        }

       
        public async Task<IActionResult> Statistics()
        {
            var today = DateTime.Today;
            var monthStart = new DateTime(today.Year, today.Month, 1);
            var yearStart = new DateTime(today.Year, 1, 1);

            var stats = new
            {
                
                TotalOrders = await _context.Orders.CountAsync(),
                OrdersToday = await _context.Orders.CountAsync(o => o.OrderDate.Date == today),
                OrdersThisMonth = await _context.Orders.CountAsync(o => o.OrderDate >= monthStart),
                OrdersThisYear = await _context.Orders.CountAsync(o => o.OrderDate >= yearStart),

                
                TotalRevenue = await _context.Orders.SumAsync(o => o.TotalAmount),
                RevenueToday = await _context.Orders.Where(o => o.OrderDate.Date == today).SumAsync(o => o.TotalAmount),
                RevenueThisMonth = await _context.Orders.Where(o => o.OrderDate >= monthStart).SumAsync(o => o.TotalAmount),

                
                TotalEmployees = await _context.Employees.CountAsync(),
                TotalEmployeeBalance = await _context.Employees.SumAsync(e => e.Balance),

                
                TotalRestaurants = await _context.Restaurants.CountAsync(r => r.IsActive),
                TotalMenuItems = await _context.MenuItems.CountAsync(m => m.IsAvailable),

                
                PopularItems = await _context.OrderItems
                    .Include(oi => oi.MenuItem)
                    .GroupBy(oi => oi.MenuItem.Name)
                    .Select(g => new { Name = g.Key, Count = g.Sum(oi => oi.Quantity) })
                    .OrderByDescending(g => g.Count)
                    .Take(5)
                    .ToListAsync(),

                
                OrderStatusBreakdown = await _context.Orders
                    .GroupBy(o => o.Status)
                    .Select(g => new { Status = g.Key, Count = g.Count() })
                    .ToListAsync()
            };

            return View(stats);
        }
    }
}
