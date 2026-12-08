using EmployeeCafeteriaOrderSystem.Models;
using Microsoft.AspNetCore.Mvc;
using EmployeeCafeteriaOrderSystem.Data;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace EmployeeCafeteriaOrderSystem.Controllers
{
    public class MenuItemsController : Controller
    {
        private readonly CaffDbContext _context;
        private readonly ILogger<MenuItemsController> _logger;

        public MenuItemsController(CaffDbContext context, ILogger<MenuItemsController> logger)
        {
            _context = context;
            _logger = logger;
        }

        
        public async Task<IActionResult> Create(int restaurantId)
        {
            var restaurant = await _context.Restaurants.FindAsync(restaurantId);
            if (restaurant == null)
            {
                return NotFound();
            }

            ViewData["RestaurantId"] = restaurantId;
            ViewData["RestaurantName"] = restaurant.Name;

            var categories = new List<string>
            {
                "Main Course", "Appetizer", "Dessert", "Drink", "Combo Meal",
                "Burger", "Pizza", "Salad", "Side Dish", "Breakfast"
            };

            ViewData["Categories"] = new SelectList(categories);

            return View();
        }

        
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(int restaurantId, [Bind("Name,Description,Price,Category,IsAvailable")] MenuItem menuItem)
        {
            var restaurant = await _context.Restaurants.FindAsync(restaurantId);
            if (restaurant == null)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                menuItem.RestaurantId = restaurantId;
                _context.Add(menuItem);
                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = $"Menu item '{menuItem.Name}' added to {restaurant.Name}";
                return RedirectToAction("ManageMenu", "Restaurants", new { id = restaurantId });
            }

            ViewData["RestaurantId"] = restaurantId;
            ViewData["RestaurantName"] = restaurant.Name;

            var categories = new List<string>
            {
                "Main Course", "Appetizer", "Dessert", "Drink", "Combo Meal",
                "Burger", "Pizza", "Salad", "Side Dish", "Breakfast"
            };

            ViewData["Categories"] = new SelectList(categories);

            return View(menuItem);
        }

        
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var menuItem = await _context.MenuItems
                .Include(m => m.Restaurant)
                .FirstOrDefaultAsync(m => m.Id == id);

            if (menuItem == null)
            {
                return NotFound();
            }

            var categories = new List<string>
            {
                "Main Course", "Appetizer", "Dessert", "Drink", "Combo Meal",
                "Burger", "Pizza", "Salad", "Side Dish", "Breakfast"
            };

            ViewData["Categories"] = new SelectList(categories, menuItem.Category);

            return View(menuItem);
        }

        
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("Id,Name,Description,Price,Category,IsAvailable,RestaurantId")] MenuItem menuItem)
        {
            if (id != menuItem.Id)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                try
                {
                    _context.Update(menuItem);
                    await _context.SaveChangesAsync();

                    TempData["SuccessMessage"] = $"Menu item '{menuItem.Name}' updated successfully";
                    return RedirectToAction("ManageMenu", "Restaurants", new { id = menuItem.RestaurantId });
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!MenuItemExists(menuItem.Id))
                    {
                        return NotFound();
                    }
                    else
                    {
                        throw;
                    }
                }
            }

            var categories = new List<string>
            {
                "Main Course", "Appetizer", "Dessert", "Drink", "Combo Meal",
                "Burger", "Pizza", "Salad", "Side Dish", "Breakfast"
            };

            ViewData["Categories"] = new SelectList(categories, menuItem.Category);

            return View(menuItem);
        }

        
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var menuItem = await _context.MenuItems
                .Include(m => m.Restaurant)
                .FirstOrDefaultAsync(m => m.Id == id);

            if (menuItem == null)
            {
                return NotFound();
            }

            
            var inOrders = await _context.OrderItems.AnyAsync(oi => oi.MenuItemId == id);
            if (inOrders)
            {
                TempData["ErrorMessage"] = "Cannot delete menu item that has been ordered. You can mark it as unavailable instead.";
                return RedirectToAction("ManageMenu", "Restaurants", new { id = menuItem.RestaurantId });
            }

            _context.MenuItems.Remove(menuItem);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Menu item '{menuItem.Name}' deleted successfully";
            return RedirectToAction("ManageMenu", "Restaurants", new { id = menuItem.RestaurantId });
        }

        private bool MenuItemExists(int id)
        {
            return _context.MenuItems.Any(e => e.Id == id);
        }
    }
}
