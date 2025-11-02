using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Co_owner_Vehicle.Services.Interfaces;
using Co_owner_Vehicle.Models;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace Co_owner_Vehicle.Pages.Payments
{
    [Authorize]
    public class IndexModel : PageModel
    {
        private readonly IPaymentService _paymentService;
        private readonly IPaymentGatewayService _paymentGatewayService;
        private readonly IConfiguration _configuration;
        private readonly ILogger<IndexModel> _logger;

        public IndexModel(
            IPaymentService paymentService,
            IPaymentGatewayService paymentGatewayService,
            IConfiguration configuration,
            ILogger<IndexModel> logger)
        {
            _paymentService = paymentService;
            _paymentGatewayService = paymentGatewayService;
            _configuration = configuration;
            _logger = logger;
        }

        public List<Payment> Payments { get; set; } = new();
        public List<Payment> OutstandingPayments { get; set; } = new();
        public List<PaymentMethod> PaymentMethods { get; set; } = new();
        public decimal Outstanding { get; set; }
        public decimal PaidTotal { get; set; }
        public int ProcessingCount { get; set; }
        public int TotalTransactions { get; set; }
        public int OutstandingCount { get; set; }

        [BindProperty(SupportsGet = true)]
        public PaymentStatus? Status { get; set; }

        [BindProperty(SupportsGet = true)]
        public PaymentMethod? PaymentMethodFilter { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? DateFilter { get; set; } // "all", "1day", "1week", "1month", "3months", "1year"

        [BindProperty(SupportsGet = true)]
        public string? SortBy { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? SortOrder { get; set; }

        [BindProperty]
        public string? PaymentMethod { get; set; }

        [BindProperty]
        public List<int> SelectedPaymentIds { get; set; } = new();

        public async Task OnGetAsync()
        {
            var userIdStr = User.FindFirst("UserId")?.Value ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (!int.TryParse(userIdStr, out int userId)) return;
            
            // Get all payments from service (sorting will be handled in View layer after filtering)
            var allPayments = await _paymentService.GetPaymentsByUserIdAsync(userId);
            OutstandingPayments = await _paymentService.GetOutstandingPaymentsAsync(userId);
            
            // Get all payment methods from service
            PaymentMethods = await _paymentService.GetAllPaymentMethodsAsync();
            
            // Apply filters first
            if (Status.HasValue)
                allPayments = allPayments.Where(p => p.Status == Status.Value).ToList();
            
            if (PaymentMethodFilter.HasValue)
                allPayments = allPayments.Where(p => p.PaymentMethod == PaymentMethodFilter.Value).ToList();
            
            // Apply date filter
            if (!string.IsNullOrEmpty(DateFilter) && DateFilter != "all")
            {
                var now = DateTime.UtcNow;
                DateTime startDate = DateFilter switch
                {
                    "1day" => now.AddDays(-1),
                    "1week" => now.AddDays(-7),
                    "1month" => now.AddMonths(-1),
                    "3months" => now.AddMonths(-3),
                    "1year" => now.AddYears(-1),
                    _ => DateTime.MinValue
                };
                
                if (startDate != DateTime.MinValue)
                {
                    allPayments = allPayments.Where(p => p.PaymentDate >= startDate).ToList();
                }
            }
            
            // Apply sorting after filtering to preserve sort order
            var isDescending = SortOrder?.ToLower() == "desc";
            Payments = (SortBy?.ToLower()) switch
            {
                "status" => isDescending 
                    ? allPayments.OrderByDescending(p => p.Status).ToList()
                    : allPayments.OrderBy(p => p.Status).ToList(),
                "method" => isDescending 
                    ? allPayments.OrderByDescending(p => p.PaymentMethod).ToList()
                    : allPayments.OrderBy(p => p.PaymentMethod).ToList(),
                "date" or "time" => isDescending 
                    ? allPayments.OrderByDescending(p => p.PaymentDate).ToList()
                    : allPayments.OrderBy(p => p.PaymentDate).ToList(),
                _ => allPayments.OrderByDescending(p => p.PaymentDate).ToList() // Default: sort by date descending
            };
            
            Outstanding = await _paymentService.GetOutstandingAmountAsync(userId);

            PaidTotal = Payments.Where(p => p.Status == PaymentStatus.Completed).Sum(p => p.Amount);
            ProcessingCount = Payments.Count(p => p.Status == PaymentStatus.Pending || p.Status == PaymentStatus.Processing);
            TotalTransactions = Payments.Count;
            OutstandingCount = Payments.Count(p => p.Status == PaymentStatus.Pending);

            // Provide simple notifications to the layout
            var notifications = new List<object>();
            if (Payments.Any())
            {
                var last = Payments.OrderByDescending(p => p.PaymentDate).First();
                notifications.Add(new { Icon="bi-credit-card", Color="bg-success", Title="Thanh toán gần nhất", Sub=$"{last.Amount:#,##0}₫ - {last.Description}" });
            }
            if (Outstanding > 0)
            {
                notifications.Add(new { Icon="bi-exclamation-circle", Color="bg-warning", Title="Công nợ chưa thanh toán", Sub=$"Tổng {Outstanding:#,##0}₫" });
            }
            ViewData["Notifications"] = notifications;
        }

        public string GetSortUrl(string column)
        {
            // Determine sort order: toggle between asc/desc if same column, otherwise default to asc
            string sortOrder;
            if (SortBy == column)
            {
                // Same column: toggle between asc and desc
                sortOrder = (SortOrder?.ToLower() == "desc") ? "asc" : "desc";
            }
            else
            {
                // Different column: start with asc
                sortOrder = "asc";
            }

            var queryParams = new Dictionary<string, string>();

            // Preserve existing query parameters from Request.Query (not from Model to ensure we get current values)
            // This ensures we preserve the filter values that user just selected, not old values from Model
            var statusFromQuery = Request.Query["status"].ToString();
            if (!string.IsNullOrEmpty(statusFromQuery))
            {
                queryParams["status"] = statusFromQuery;
            }
            else if (Status.HasValue)
            {
                // Fallback to Model.Status if not in query string (for initial page load)
                queryParams["status"] = Status.Value.ToString();
            }
            
            var paymentMethodFromQuery = Request.Query["paymentMethodFilter"].ToString();
            if (!string.IsNullOrEmpty(paymentMethodFromQuery))
            {
                queryParams["paymentMethodFilter"] = paymentMethodFromQuery;
            }
            else if (PaymentMethodFilter.HasValue)
            {
                queryParams["paymentMethodFilter"] = ((int)PaymentMethodFilter.Value).ToString();
            }
            
            var dateFilterFromQuery = Request.Query["dateFilter"].ToString();
            if (!string.IsNullOrEmpty(dateFilterFromQuery))
            {
                queryParams["dateFilter"] = dateFilterFromQuery;
            }
            else if (!string.IsNullOrEmpty(DateFilter))
            {
                queryParams["dateFilter"] = DateFilter;
            }

            // Set new sort parameters
            queryParams["sortBy"] = column;
            queryParams["sortOrder"] = sortOrder;

            var queryStringBuilder = string.Join("&", queryParams.Select(kvp => $"{kvp.Key}={kvp.Value}"));
            return $"{Request.Path}?{queryStringBuilder}";
        }

        public string GetSortIcon(string column)
        {
            if (SortBy != column)
                return "bi-arrow-down-up text-muted";

            return SortOrder == "desc" ? "bi-arrow-down" : "bi-arrow-up";
        }

        public async Task<IActionResult> OnPostProcessPaymentAsync()
        {
            try
            {
                var userIdStr = User.FindFirst("UserId")?.Value ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                if (!int.TryParse(userIdStr, out int userId))
                {
                    TempData["Error"] = "Không tìm thấy thông tin người dùng";
                    return RedirectToPage();
                }

                if (SelectedPaymentIds == null || !SelectedPaymentIds.Any())
                {
                    TempData["Error"] = "Vui lòng chọn ít nhất một khoản thanh toán";
                    return RedirectToPage();
                }

                // Get selected payments
                var selectedPayments = new List<Payment>();
                foreach (var paymentId in SelectedPaymentIds)
                {
                    var payment = await _paymentService.GetPaymentByIdAsync(paymentId);
                    if (payment != null && payment.UserId == userId && 
                        (payment.Status == PaymentStatus.Pending || payment.Status == PaymentStatus.Processing))
                    {
                        selectedPayments.Add(payment);
                    }
                }

                if (!selectedPayments.Any())
                {
                    TempData["Error"] = "Không tìm thấy khoản thanh toán hợp lệ";
                    return RedirectToPage();
                }

                // Calculate total amount
                var totalAmount = selectedPayments.Sum(p => p.Amount);

                // Determine payment method
                var paymentMethod = PaymentMethod?.ToLower() switch
                {
                    "vnpay" => Models.PaymentMethod.EWallet,
                    "momo" => Models.PaymentMethod.EWallet,
                    "zalo" => Models.PaymentMethod.EWallet,
                    "bank" => Models.PaymentMethod.BankTransfer,
                    _ => Models.PaymentMethod.EWallet // Default for VNPay
                };

                // If only one payment, use existing payment
                Payment paymentToProcess;
                int? aggregatedPaymentId = null;
                
                if (selectedPayments.Count == 1)
                {
                    paymentToProcess = selectedPayments.First();
                    // Update payment method if needed
                    if (paymentToProcess.PaymentMethod != paymentMethod)
                    {
                        paymentToProcess.PaymentMethod = paymentMethod;
                        await _paymentService.UpdatePaymentAsync(paymentToProcess);
                    }
                }
                else
                {
                    // For multiple payments, create a temporary aggregated payment object for VNPay URL
                    // This payment will NOT be saved to DB, only used to create payment URL
                    var firstPayment = selectedPayments.First();
                    var paymentIds = selectedPayments.Select(p => p.PaymentId).ToList();
                    var paymentIdsString = string.Join("_", paymentIds);
                    
                    // Create temporary payment object (not saved to DB yet)
                    paymentToProcess = new Payment
                    {
                        UserId = userId,
                        ExpenseId = firstPayment.ExpenseId ?? 0,
                        Amount = totalAmount,
                        PaymentMethod = paymentMethod,
                        PaymentDate = DateTime.UtcNow,
                        Description = $"Thanh toán tổng hợp {selectedPayments.Count} khoản (Payment IDs: {string.Join(", ", paymentIds.Select(id => $"#{id}"))})",
                        PaymentReference = $"Aggregated_{paymentIdsString}",
                        Status = PaymentStatus.Pending
                    };
                    
                    // Save aggregated payment temporarily to get PaymentId for VNPay
                    paymentToProcess = await _paymentService.CreatePaymentAsync(paymentToProcess);
                    aggregatedPaymentId = paymentToProcess.PaymentId;
                    
                    // Store aggregated payment info in individual payments for callback tracking
                    // Format: "AggregatedRef_AggregatedPaymentId_PaymentId1_PaymentId2_PaymentId3"
                    foreach (var payment in selectedPayments)
                    {
                        payment.PaymentReference = $"AggregatedRef_{aggregatedPaymentId}_{paymentIdsString}";
                        await _paymentService.UpdatePaymentAsync(payment);
                    }
                    
                    // Delete aggregated payment immediately since we only needed it for PaymentId
                    // The actual status updates will be done via individual payments
                    try
                    {
                        await _paymentService.DeletePaymentAsync(aggregatedPaymentId.Value);
                        _logger.LogInformation($"Deleted temporary aggregated payment {aggregatedPaymentId} immediately after creation");
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, $"Could not delete temporary aggregated payment {aggregatedPaymentId}, will be cleaned up in callback");
                    }
                }

                // Get return URL from configuration
                var returnUrl = _configuration["PaymentGateways:VNPay:ReturnUrl"] ?? 
                               $"{Request.Scheme}://{Request.Host}/Payments/Callback";

                // Create payment URL from gateway (VNPay)
                var paymentUrl = _paymentGatewayService.CreatePaymentUrl(paymentToProcess, returnUrl);

                _logger.LogInformation($"Created payment URL for PaymentId: {paymentToProcess.PaymentId}, UserId: {userId}, Amount: {totalAmount}");

                // Redirect to payment gateway
                return Redirect(paymentUrl);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing payment from modal");
                TempData["Error"] = $"Lỗi tạo thanh toán: {ex.Message}";
                return RedirectToPage();
            }
        }
    }
}

