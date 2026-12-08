using EmployeeCafeteriaOrderSystem.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using EmployeeCafeteriaOrderSystem.Data;
using Microsoft.EntityFrameworkCore;

namespace EmployeeCafeteriaOrderSystem.Controllers
{
    public class EmployeesController : Controller
    {
   
    
        
            private readonly CaffDbContext _context;
            private readonly ILogger<EmployeesController> _logger;

            public EmployeesController(CaffDbContext context, ILogger<EmployeesController> logger)
            {
                _context = context;
                _logger = logger;
            }

            
            public async Task<IActionResult> Index()
            {
                var employees = await _context.Employees
                    .OrderBy(e => e.Name)
                    .ToListAsync();
                return View(employees);
            }

            
            public async Task<IActionResult> Details(int? id)
            {
                if (id == null)
                {
                    return NotFound();
                }

                var employee = await _context.Employees
                    .Include(e => e.Orders)
                        .ThenInclude(o => o.OrderItems)
                        .ThenInclude(oi => oi.MenuItem)
                    .Include(e => e.Orders)
                        .ThenInclude(o => o.OrderItems)
                        .ThenInclude(oi => oi.MenuItem.Restaurant)
                    .FirstOrDefaultAsync(m => m.Id == id);

                if (employee == null)
                {
                    return NotFound();
                }

                
                var transactions = await _context.Transactions
                    .Where(t => t.EmployeeId == id)
                    .OrderByDescending(t => t.TransactionDate)
                    .Take(10)
                    .ToListAsync();

                ViewData["Transactions"] = transactions;

                return View(employee);
            }

            
            public IActionResult Create()
            {
                return View();
            }

            
            [HttpPost]
            [ValidateAntiForgeryToken]
            public async Task<IActionResult> Create([Bind("Name,EmployeeNumber")] Employee employee)
            {
                if (ModelState.IsValid)
                {
                    
                    var existingEmployee = await _context.Employees
                        .FirstOrDefaultAsync(e => e.EmployeeNumber == employee.EmployeeNumber);

                    if (existingEmployee != null)
                    {
                        ModelState.AddModelError("EmployeeNumber", "Employee number already exists");
                        return View(employee);
                    }

                    employee.Balance = 0;
                    employee.LastDepositMonth = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1);
                    employee.BonusCounter = 0;

                    _context.Add(employee);
                    await _context.SaveChangesAsync();

                    TempData["SuccessMessage"] = $"Employee {employee.Name} created successfully!";
                    return RedirectToAction(nameof(Index));
                }
                return View(employee);
            }

            
            public async Task<IActionResult> Deposit(int? id)
            {
                var model = new DepositViewModel();

                if (id.HasValue)
                {
                    var employee = await _context.Employees.FindAsync(id);
                    if (employee != null)
                    {
                        model.EmployeeId = employee.Id;
                        model.EmployeeNumber = employee.EmployeeNumber;
                        model.CurrentBalance = employee.Balance;
                        model.EmployeeName = employee.Name;
                    }
                }

                ViewBag.Employees = await GetEmployeesSelectList();
                return View(model);
            }

            
            [HttpPost]
            [ValidateAntiForgeryToken]
            public async Task<IActionResult> Deposit(DepositViewModel model)
            {
                if (!ModelState.IsValid)
                {
                    ViewBag.Employees = await GetEmployeesSelectList();
                    return View(model);
                }

                await using var transaction = await _context.Database.BeginTransactionAsync();

                try
                {
                    
                    var employee = await _context.Employees.FindAsync(model.EmployeeId);
                    if (employee == null)
                    {
                        ModelState.AddModelError("", "Employee not found");
                        ViewBag.Employees = await GetEmployeesSelectList();
                        return View(model);
                    }

                    
                    if (employee.EmployeeNumber != model.EmployeeNumber)
                    {
                        ModelState.AddModelError("EmployeeNumber", "Employee number does not match selected employee");
                        ViewBag.Employees = await GetEmployeesSelectList();
                        model.CurrentBalance = employee.Balance;
                        model.EmployeeName = employee.Name;
                        return View(model);
                    }

                    var currentDate = DateTime.Now;
                    var currentMonthYear = new DateTime(currentDate.Year, currentDate.Month, 1);

                    
                    if (employee.LastDepositMonth < currentMonthYear)
                    {
                        employee.BonusCounter = 0;
                        _logger.LogInformation($"New month detected. Reset bonus counter for employee {employee.EmployeeNumber}");
                    }

                    
                    decimal totalForCalculation = employee.BonusCounter + model.DepositAmount;
                    decimal bonus = CalculateBonus(totalForCalculation, model.DepositAmount);

                    
                    decimal oldBalance = employee.Balance;
                    employee.Balance += model.DepositAmount + bonus;

                    
                    decimal totalAfterBonus = totalForCalculation;
                    while (totalAfterBonus >= 250)
                    {
                        totalAfterBonus -= 250;
                    }
                    employee.BonusCounter = totalAfterBonus;

                    employee.LastDepositMonth = currentMonthYear;

                    
                    var transactionRecord = new Transaction
                    {
                        EmployeeId = employee.Id,
                        Amount = model.DepositAmount,
                        BonusAmount = bonus,
                        TransactionDate = DateTime.Now,
                        TransactionType = TransactionType.Deposit,
                        NewBalance = employee.Balance,
                        Reference = $"DEP-{DateTime.Now:yyyyMMddHHmmss}"
                    };
                    _context.Transactions.Add(transactionRecord);

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();

                    _logger.LogInformation($"Deposit successful. Employee: {employee.EmployeeNumber}, Deposit: R{model.DepositAmount}, Bonus: R{bonus}, New Balance: R{employee.Balance}");

                    TempData["SuccessMessage"] = $"Deposit successful! R{model.DepositAmount} deposited, R{bonus} bonus awarded. New balance: R{employee.Balance}";
                    return RedirectToAction(nameof(Details), new { id = employee.Id });
                }
                catch (DbUpdateConcurrencyException ex)
                {
                    await transaction.RollbackAsync();
                    _logger.LogError(ex, "Concurrency error during deposit");
                    ModelState.AddModelError("", "Transaction failed due to concurrency conflict. Please try again.");
                    ViewBag.Employees = await GetEmployeesSelectList();
                    return View(model);
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    _logger.LogError(ex, "Error processing deposit");
                    ModelState.AddModelError("", "An error occurred while processing your deposit. Please try again.");
                    ViewBag.Employees = await GetEmployeesSelectList();
                    return View(model);
                }
            }

            
            [HttpGet]
            public async Task<IActionResult> GetEmployeeInfo(string employeeNumber)
            {
                var employee = await _context.Employees
                    .FirstOrDefaultAsync(e => e.EmployeeNumber == employeeNumber);

                if (employee == null)
                {
                    return Json(new { success = false, message = "Employee not found" });
                }

                return Json(new
                {
                    success = true,
                    employeeId = employee.Id,
                    employeeName = employee.Name,
                    currentBalance = employee.Balance,
                    lastDepositMonth = employee.LastDepositMonth.ToString("MMMM yyyy"),
                    bonusCounter = employee.BonusCounter
                });
            }

            
            private decimal CalculateBonus(decimal currentMonthTotal, decimal depositAmount)
            {
                decimal bonus = 0;

                
                decimal totalForCalculation = currentMonthTotal;

                while (totalForCalculation >= 250)
                {
                    bonus += 500;
                    totalForCalculation -= 250;
                }

                return bonus;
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

