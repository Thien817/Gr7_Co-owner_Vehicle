using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Co_owner_Vehicle.Services.Interfaces;
using Co_owner_Vehicle.Models;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace Co_owner_Vehicle.Pages.Payments
{
    [Authorize]
    public class PayModel : PageModel
    {
        private readonly IPaymentService _paymentService;
        private readonly IExpenseService _expenseService;
        private readonly IPaymentGatewayService _paymentGatewayService;
        private readonly IConfiguration _configuration;
        private readonly ILogger<PayModel> _logger;

        public PayModel(
            IPaymentService paymentService, 
            IExpenseService expenseService,
            IPaymentGatewayService paymentGatewayService,
            IConfiguration configuration,
            ILogger<PayModel> logger)
        {
            _paymentService = paymentService;
            _expenseService = expenseService;
            _paymentGatewayService = paymentGatewayService;
            _configuration = configuration;
            _logger = logger;
        }

        public Expense? Expense { get; set; }
        public decimal OutstandingForUser { get; set; }

        [BindProperty]
        public int? ExpenseId { get; set; }

        [BindProperty]
        public string? PaymentMethod { get; set; }

        [BindProperty]
        public decimal? Amount { get; set; }

        public async Task<IActionResult> OnGetAsync(int? expenseId)
        {
            if (expenseId == null) return NotFound();
            Expense = await _expenseService.GetExpenseByIdAsync(expenseId.Value);
            if (Expense == null) return NotFound();

            var userIdStr = User.FindFirst("UserId")?.Value ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (int.TryParse(userIdStr, out int userId))
            {
                OutstandingForUser = await _paymentService.GetOutstandingAmountAsync(userId);
            }
            return Page();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            try
            {
                if (ExpenseId == null || Amount == null || Amount <= 0)
                {
                    TempData["Error"] = "Vui lòng nhập đầy đủ thông tin";
                    return RedirectToPage("/Payments/Pay", new { expenseId = ExpenseId });
                }

                var userIdStr = User.FindFirst("UserId")?.Value ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                if (!int.TryParse(userIdStr, out int userId))
                {
                    TempData["Error"] = "Không tìm thấy thông tin người dùng";
                    return RedirectToPage("/Payments/Pay", new { expenseId = ExpenseId });
                }

                // Get expense
                var expense = await _expenseService.GetExpenseByIdAsync(ExpenseId.Value);
                if (expense == null)
                {
                    TempData["Error"] = "Không tìm thấy chi phí";
                    return RedirectToPage("/Payments/Index");
                }

                // Determine payment method
                var paymentMethod = PaymentMethod?.ToLower() switch
                {
                    "vnpay" => Models.PaymentMethod.EWallet,
                    "momo" => Models.PaymentMethod.EWallet,
                    "zalo" => Models.PaymentMethod.EWallet,
                    "bank" => Models.PaymentMethod.BankTransfer,
                    "cash" => Models.PaymentMethod.Cash,
                    _ => Models.PaymentMethod.EWallet // Default to EWallet for VNPay
                };

                // Create payment record
                var payment = await _paymentService.CreatePaymentForExpenseAsync(
                    ExpenseId.Value, 
                    userId, 
                    Amount.Value, 
                    paymentMethod);

                // Get return URL from configuration
                var returnUrl = _configuration["PaymentGateways:VNPay:ReturnUrl"] ?? 
                               $"{Request.Scheme}://{Request.Host}/Payments/Callback";

                // Create payment URL from gateway (VNPay)
                var paymentUrl = _paymentGatewayService.CreatePaymentUrl(payment, returnUrl);

                _logger.LogInformation($"Created payment URL for PaymentId: {payment.PaymentId}, UserId: {userId}");

                // Redirect to payment gateway
                return Redirect(paymentUrl);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating payment");
                TempData["Error"] = $"Lỗi tạo thanh toán: {ex.Message}";
                return RedirectToPage("/Payments/Pay", new { expenseId = ExpenseId });
            }
        }
    }
}

