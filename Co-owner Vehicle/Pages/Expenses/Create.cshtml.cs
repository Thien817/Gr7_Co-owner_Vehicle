using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Co_owner_Vehicle.Services.Interfaces;
using Co_owner_Vehicle.Models;
using Co_owner_Vehicle.Helpers;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Co_owner_Vehicle.Pages.Expenses
{
    [Authorize]
    public class CreateModel : PageModel
    {
        private readonly IExpenseService _expenseService;
        private readonly IVehicleService _vehicleService;
        private readonly IGroupService _groupService;

        public CreateModel(
            IExpenseService expenseService,
            IVehicleService vehicleService,
            IGroupService groupService)
        {
            _expenseService = expenseService;
            _vehicleService = vehicleService;
            _groupService = groupService;
        }

        public List<ExpenseCategory> Categories { get; set; } = new();
        public List<Vehicle> Vehicles { get; set; } = new();
        public List<CoOwnerGroup> Groups { get; set; } = new();
        
        // Dictionary để lưu ownership shares theo groupId (với User info)
        public Dictionary<int, List<OwnershipShareViewModel>> GroupOwnershipShares { get; set; } = new();

        [BindProperty]
        public int? VehicleId { get; set; }

        [BindProperty]
        public int? GroupId { get; set; }

        [BindProperty]
        public int? ExpenseCategoryId { get; set; }

        [BindProperty]
        public string? ExpenseTitle { get; set; }

        [BindProperty]
        public string? Description { get; set; }

        [BindProperty]
        public decimal? Amount { get; set; }

        [BindProperty]
        public DateTime ExpenseDate { get; set; } = DateTime.UtcNow;

        [BindProperty]
        public SplitMethod SplitMethod { get; set; } = SplitMethod.ByOwnership;

        [BindProperty]
        public ExpenseStatus Status { get; set; } = ExpenseStatus.Pending;

        [BindProperty]
        public string? VendorName { get; set; }

        public async Task OnGetAsync()
        {
            await LoadCategoriesAsync();
            await LoadVehiclesAsync();
            await LoadGroupsAsync();
            await LoadOwnershipSharesAsync();
        }

        private async Task LoadCategoriesAsync()
        {
            Categories = (await _expenseService.GetAllExpenseCategoriesAsync())
                .OrderBy(c => c.CategoryName)
                .ToList();
        }

        private async Task LoadVehiclesAsync()
        {
            var currentUserId = this.GetCurrentUserId();
            var isAdmin = this.IsAdmin();
            var isStaff = this.IsStaff();

            if (isAdmin || isStaff)
            {
                Vehicles = (await _vehicleService.GetAllVehiclesAsync())
                    .Where(v => v.Status == VehicleStatus.Active)
                    .OrderBy(v => v.Brand)
                    .ThenBy(v => v.Model)
                    .ToList();
            }
            else
            {
                var userGroups = await _groupService.GetGroupsByUserIdAsync(currentUserId);
                var vehicleIds = userGroups.Select(g => g.VehicleId).Distinct().ToList();
                var allVehicles = await _vehicleService.GetAllVehiclesAsync();
                Vehicles = allVehicles
                    .Where(v => vehicleIds.Contains(v.VehicleId) && v.Status == VehicleStatus.Active)
                    .OrderBy(v => v.Brand)
                    .ThenBy(v => v.Model)
                    .ToList();
            }
        }

        private async Task LoadGroupsAsync()
        {
            var currentUserId = this.GetCurrentUserId();
            var isAdmin = this.IsAdmin();
            var isStaff = this.IsStaff();

            if (isAdmin || isStaff)
            {
                Groups = await _groupService.GetAllGroupsAsync();
            }
            else
            {
                Groups = await _groupService.GetGroupsByUserIdAsync(currentUserId);
            }

            Groups = Groups
                .Where(g => g.Status == GroupStatus.Active)
                .OrderBy(g => g.GroupName)
                .ToList();
        }

        private async Task LoadOwnershipSharesAsync()
        {
            foreach (var group in Groups)
            {
                var shares = await _groupService.GetOwnershipSharesAsync(group.CoOwnerGroupId);
                GroupOwnershipShares[group.CoOwnerGroupId] = shares
                    .OrderByDescending(s => s.Percentage)
                    .Select(s => new OwnershipShareViewModel
                    {
                        UserId = s.UserId,
                        Percentage = s.Percentage,
                        UserName = s.User != null ? (s.User.FirstName + " " + s.User.LastName).Trim() : $"User {s.UserId}"
                    })
                    .ToList();
            }
        }

        public async Task<IActionResult> OnPostAsync()
        {
            if (!ModelState.IsValid)
            {
                await LoadCategoriesAsync();
                await LoadVehiclesAsync();
                await LoadGroupsAsync();
                await LoadOwnershipSharesAsync();
                return Page();
            }

            // Validate required fields
            if (!VehicleId.HasValue || !GroupId.HasValue || !ExpenseCategoryId.HasValue || 
                string.IsNullOrWhiteSpace(ExpenseTitle) || !Amount.HasValue || Amount.Value <= 0)
            {
                ModelState.AddModelError(string.Empty, "Vui lòng điền đầy đủ thông tin bắt buộc");
                await LoadCategoriesAsync();
                await LoadVehiclesAsync();
                await LoadGroupsAsync();
                await LoadOwnershipSharesAsync();
                return Page();
            }

            try
            {
                // Reload groups to validate
                await LoadGroupsAsync();
                
                // Validate group belongs to vehicle
                var group = Groups.FirstOrDefault(g => g.CoOwnerGroupId == GroupId.Value);
                if (group == null || group.VehicleId != VehicleId.Value)
                {
                    ModelState.AddModelError(string.Empty, "Nhóm được chọn không thuộc về xe đã chọn");
                    await LoadCategoriesAsync();
                    await LoadVehiclesAsync();
                    await LoadOwnershipSharesAsync();
                    return Page();
                }

                // Create Expense object
                var expense = new Expense
                {
                    VehicleId = VehicleId.Value,
                    CoOwnerGroupId = GroupId.Value,
                    ExpenseCategoryId = ExpenseCategoryId.Value,
                    ExpenseTitle = ExpenseTitle!,
                    Description = Description,
                    Amount = Amount.Value,
                    ExpenseDate = ExpenseDate,
                    SplitMethod = SplitMethod,
                    Status = Status,
                    VendorName = VendorName,
                    CreatedAt = DateTime.UtcNow
                };

                // Save to database
                await _expenseService.CreateExpenseAsync(expense);

                TempData["Success"] = $"Đã thêm chi phí '{ExpenseTitle}' thành công!";
                return RedirectToPage("/Expenses/Index");
            }
            catch (Exception ex)
            {
                ModelState.AddModelError(string.Empty, $"Lỗi khi lưu chi phí: {ex.Message}");
                await LoadCategoriesAsync();
                await LoadVehiclesAsync();
                await LoadGroupsAsync();
                await LoadOwnershipSharesAsync();
                return Page();
            }
        }
    }

    public class OwnershipShareViewModel
    {
        public int UserId { get; set; }
        public decimal Percentage { get; set; }
        public string UserName { get; set; } = string.Empty;
    }
}