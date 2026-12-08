using System.Diagnostics;
using EmployeeCafeteriaOrderSystem.Models;
using Microsoft.EntityFrameworkCore;
using EmployeeCafeteriaOrderSystem.Data;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeCafeteriaOrderSystem.Controllers
{
    
        public class HomeController : Controller
        {
            private readonly CaffDbContext _context;
            private readonly ILogger<HomeController> _logger;

            public HomeController(CaffDbContext context, ILogger<HomeController> logger)
            {
                _context = context;
                _logger = logger;
            }

            public async Task<IActionResult> Index()
            {
                var viewModel = new DashboardViewModel
                {
                    TotalEmployees = await _context.Employees.CountAsync(),
                    TotalRestaurants = await _context.Restaurants.CountAsync(r => r.IsActive),
                    TotalOrdersToday = await _context.Orders
                        .Where(o => o.OrderDate.Date == DateTime.Today)
                        .CountAsync(),
                    TotalBalance = await _context.Employees.SumAsync(e => e.Balance),
                    TotalOrders = await _context.Orders.CountAsync(),
                    TotalRevenue = await _context.Orders.SumAsync(o => o.TotalAmount)
                };

                
                viewModel.RecentOrders = await _context.Orders
                    .Include(o => o.Employee)
                    .OrderByDescending(o => o.OrderDate)
                    .Take(5)
                    .ToListAsync();

                
                viewModel.TopEmployees = await _context.Employees
                    .OrderByDescending(e => e.Balance)
                    .Take(5)
                    .ToListAsync();

                
                viewModel.ActiveRestaurants = await _context.Restaurants
                    .Where(r => r.IsActive)
                    .Include(r => r.MenuItems)
                    .Take(4)
                    .ToListAsync();

                return View(viewModel);
            }

            public IActionResult Privacy()
            {
                return View();
            }
        }

        public class DashboardViewModel
        {
            public int TotalEmployees { get; set; }
            public int TotalRestaurants { get; set; }
            public int TotalOrdersToday { get; set; }
            public decimal TotalBalance { get; set; }
            public int TotalOrders { get; set; }
            public decimal TotalRevenue { get; set; }
            public List<Models.Order> RecentOrders { get; set; } = new();
            public List<Models.Employee> TopEmployees { get; set; } = new();
            public List<Models.Restaurant> ActiveRestaurants { get; set; } = new();
        }
    }

