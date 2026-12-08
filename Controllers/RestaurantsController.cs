using EmployeeCafeteriaOrderSystem.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using EmployeeCafeteriaOrderSystem.Data;

namespace EmployeeCafeteriaOrderSystem.Controllers
{
     
        public class RestaurantsController : Controller
        {
            private readonly CaffDbContext _context;
            private readonly ILogger<RestaurantsController> _logger;

            public RestaurantsController(CaffDbContext context, ILogger<RestaurantsController> logger)
            {
                _context = context;
                _logger = logger;
            }

            
            public async Task<IActionResult> Index()
            {
                var restaurants = await _context.Restaurants
                    .Include(r => r.MenuItems)
                    .Where(r => r.IsActive)
                    .OrderBy(r => r.Name)
                    .ToListAsync();
                return View(restaurants);
            }

            
            public IActionResult Create()
            {
                return View();
            }

            
            [HttpPost]
            [ValidateAntiForgeryToken]
            public async Task<IActionResult> Create([Bind("Name,LocationDescription,ContactNumber,OpeningHours,IsActive")] Restaurant restaurant)
            {
                if (ModelState.IsValid)
                {
                    _context.Add(restaurant);
                    await _context.SaveChangesAsync();

                    TempData["SuccessMessage"] = $"Restaurant {restaurant.Name} created successfully!";
                    return RedirectToAction(nameof(Index));
                }
                return View(restaurant);
            }

            
            public async Task<IActionResult> ManageMenu(int? id)
            {
                if (id == null)
                {
                    return NotFound();
                }

                var restaurant = await _context.Restaurants
                    .Include(r => r.MenuItems)
                    .FirstOrDefaultAsync(r => r.Id == id);

                if (restaurant == null)
                {
                    return NotFound();
                }

                ViewData["RestaurantId"] = id;
                ViewData["RestaurantName"] = restaurant.Name;

                return View(restaurant.MenuItems.ToList());
            }

            
            public async Task<IActionResult> Delete(int? id)
            {
                if (id == null)
                {
                    return NotFound();
                }

                var restaurant = await _context.Restaurants
                    .FirstOrDefaultAsync(m => m.Id == id);

                if (restaurant == null)
                {
                    return NotFound();
                }

                
                var hasMenuItems = await _context.MenuItems.AnyAsync(m => m.RestaurantId == id);
                if (hasMenuItems)
                {
                    TempData["ErrorMessage"] = "Cannot delete restaurant with existing menu items. Please delete menu items first.";
                    return RedirectToAction(nameof(Index));
                }

                _context.Restaurants.Remove(restaurant);
                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = $"Restaurant {restaurant.Name} deleted successfully!";
                return RedirectToAction(nameof(Index));
            }
        }
}

