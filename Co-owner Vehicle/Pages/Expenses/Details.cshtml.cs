using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Co_owner_Vehicle.Services.Interfaces;
using Co_owner_Vehicle.Models;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Linq;

namespace Co_owner_Vehicle.Pages.Expenses
{
    [Authorize]
    public class DetailsModel : PageModel
    {
        private readonly IExpenseService _expenseService;
        private readonly IPaymentService _paymentService;
        private readonly IGroupService _groupService;
        private readonly IUserService _userService;

        public DetailsModel(
            IExpenseService expenseService,
            IPaymentService paymentService,
            IGroupService groupService,
            IUserService userService)
        {
            _expenseService = expenseService;
            _paymentService = paymentService;
            _groupService = groupService;
            _userService = userService;
        }

        public Expense? Expense { get; set; }
        public Dictionary<int, decimal> Split { get; set; } = new();
        public List<Payment> Payments { get; set; } = new();
        public Dictionary<int, User> Users { get; set; } = new();
        public Dictionary<int, decimal> OwnershipPercentages { get; set; } = new();

        public async Task<IActionResult> OnGetAsync(int? id)
        {
            if (id == null) return NotFound();
            
            Expense = await _expenseService.GetExpenseByIdAsync(id.Value);
            if (Expense == null) return NotFound();
            
            // Load split calculation
            Split = await _expenseService.CalculateExpenseSplitAsync(id.Value);
            
            // Load payments for this expense
            Payments = await _paymentService.GetPaymentsByExpenseIdAsync(id.Value);
            
            // Load ownership shares to get percentages
            if (Expense.CoOwnerGroupId > 0)
            {
                var ownershipShares = await _groupService.GetOwnershipSharesAsync(Expense.CoOwnerGroupId);
                foreach (var share in ownershipShares)
                {
                    OwnershipPercentages[share.UserId] = share.Percentage;
                }
            }
            
            // Load user information for split and payments
            var userIds = Split.Keys.Union(Payments.Select(p => p.UserId)).Distinct().ToList();
            foreach (var userId in userIds)
            {
                var user = await _userService.GetUserByIdAsync(userId);
                if (user != null)
                {
                    Users[userId] = user;
                }
            }
            
            return Page();
        }
    }
}

