using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Authorization;
using Co_owner_Vehicle.Services.Interfaces;
using Co_owner_Vehicle.Models;
using System.Collections.Generic;
using System.Linq;

namespace Co_owner_Vehicle.Pages.Payments
{
    [AllowAnonymous]
    public class CallbackModel : PageModel
    {
        private readonly IPaymentGatewayService _paymentGatewayService;
        private readonly IPaymentService _paymentService;
        private readonly ILogger<CallbackModel> _logger;

        public CallbackModel(
            IPaymentGatewayService paymentGatewayService,
            IPaymentService paymentService,
            ILogger<CallbackModel> logger)
        {
            _paymentGatewayService = paymentGatewayService;
            _paymentService = paymentService;
            _logger = logger;
        }

        public PaymentResult? PaymentResult { get; set; }
        public Payment? Payment { get; set; }
        public string Message { get; set; } = string.Empty;
        public bool IsSuccess { get; set; }

        public async Task<IActionResult> OnGetAsync()
        {
            try
            {
                // Convert query parameters to dictionary
                // Note: Request.Query automatically URL decodes values
                var queryParams = Request.Query
                    .Where(kvp => !string.IsNullOrEmpty(kvp.Value.ToString()) && kvp.Key != "vnp_SecureHashType")
                    .ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToString() ?? string.Empty);
                
                _logger.LogInformation($"Received callback with {queryParams.Count} parameters. Keys: {string.Join(", ", queryParams.Keys)}");

                if (queryParams.Count == 0)
                {
                    Message = "Không có thông tin thanh toán";
                    return Page();
                }

                // Process callback from payment gateway
                PaymentResult = _paymentGatewayService.ProcessCallback(queryParams);

                if (PaymentResult == null)
                {
                    Message = "Lỗi xử lý callback từ payment gateway";
                    _logger.LogError("PaymentResult is null after ProcessCallback");
                    return Page();
                }

                _logger.LogInformation($"PaymentResult: Success={PaymentResult.Success}, ResponseCode={PaymentResult.ResponseCode}, Message={PaymentResult.Message}");

                // Extract payment ID from transaction reference
                // vnp_TxnRef format: "PaymentId_Timestamp" (e.g., "123_20251102181300")
                // Or legacy format: just "PaymentId" (for backward compatibility)
                var txnRef = queryParams.GetValueOrDefault("vnp_TxnRef") ?? 
                             PaymentResult.AdditionalData.GetValueOrDefault("vnp_TxnRef") ?? 
                             string.Empty;

                int paymentId;
                if (string.IsNullOrEmpty(txnRef))
                {
                    Message = "Không tìm thấy thông tin payment";
                    return Page();
                }

                // Check if it's in new format (PaymentId_Timestamp)
                var underscoreIndex = txnRef.IndexOf('_');
                if (underscoreIndex > 0)
                {
                    // New format: extract PaymentId (part before underscore)
                    var paymentIdStr = txnRef.Substring(0, underscoreIndex);
                    if (!int.TryParse(paymentIdStr, out paymentId))
                    {
                        Message = "Không tìm thấy thông tin payment";
                        return Page();
                    }
                }
                else
                {
                    // Legacy format: entire string is PaymentId
                    if (!int.TryParse(txnRef, out paymentId))
                    {
                        Message = "Không tìm thấy thông tin payment";
                        return Page();
                    }
                }

                // Get payment from database
                Payment = await _paymentService.GetPaymentByIdAsync(paymentId);

                // If payment not found, it might be a deleted aggregated payment
                // Try to find from individual payments' PaymentReference
                if (Payment == null)
                {
                    await ProcessAggregatedPaymentFromIndividualPaymentsAsync(paymentId, PaymentResult);
                    return Page();
                }

                // Check if this is an aggregated payment reference stored in individual payments
                // Format: "AggregatedRef_AggregatedPaymentId_PaymentId1_PaymentId2_PaymentId3"
                var isAggregatedRef = !string.IsNullOrEmpty(Payment.PaymentReference) && 
                                     Payment.PaymentReference.StartsWith("AggregatedRef_");
                
                if (isAggregatedRef)
                {
                    // Parse aggregated payment info from PaymentReference
                    var refParts = Payment.PaymentReference.Replace("AggregatedRef_", "").Split('_');
                    if (refParts.Length >= 3)
                    {
                        var aggregatedIdStr = refParts[0];
                        var originalPaymentIds = refParts.Skip(1).Select(idStr => 
                            int.TryParse(idStr, out int id) ? id : (int?)null).Where(id => id.HasValue).Select(id => id!.Value).ToList();
                        
                        if (PaymentResult.Success)
                        {
                            // Create new Completed payments instead of updating
                            await CreateNewCompletedPaymentsFromAggregatedAsync(
                                int.TryParse(aggregatedIdStr, out int aggId) ? aggId : 0, 
                                $"Aggregated_{string.Join("_", originalPaymentIds)}", 
                                PaymentResult.TransactionId ?? "");
                            
                            IsSuccess = true;
                            Message = PaymentResult.Message ?? "Thanh toán thành công!";
                        }
                        else
                        {
                            // For Failed, use existing update logic
                            await ProcessAggregatedPaymentResultAsync(null, $"Aggregated_{string.Join("_", originalPaymentIds)}", PaymentStatus.Failed, PaymentResult.TransactionId, PaymentResult.Message);
                            
                            IsSuccess = false;
                            Message = PaymentResult.Message ?? "Thanh toán thất bại";
                        }
                        
                        return Page();
                    }
                }

                // Store original reference before updating
                var originalReference = Payment.PaymentReference;
                var isAggregatedPayment = !string.IsNullOrEmpty(originalReference) && originalReference.StartsWith("Aggregated_");

                // If this is an aggregated payment (shouldn't happen if deleted, but handle just in case)
                if (isAggregatedPayment && (Payment.Status == PaymentStatus.Pending || Payment.Status == PaymentStatus.Processing))
                {
                    if (PaymentResult.Success)
                    {
                        // Create new Completed payments instead of updating
                        await CreateNewCompletedPaymentsFromAggregatedAsync(paymentId, originalReference, PaymentResult.TransactionId ?? "");
                        
                        IsSuccess = true;
                        Message = PaymentResult.Message ?? "Thanh toán thành công!";
                    }
                    else
                    {
                        // For Failed, use existing update logic
                        await ProcessAggregatedPaymentResultAsync(paymentId, originalReference, PaymentStatus.Failed, PaymentResult.TransactionId, PaymentResult.Message);
                        
                        IsSuccess = false;
                        Message = PaymentResult.Message ?? "Thanh toán thất bại";
                    }
                    
                    return Page();
                }

                // Update payment status based on result
                if (PaymentResult.Success)
                {
                    // Create new payment records with Completed status instead of updating Pending payments
                    if (Payment.Status != PaymentStatus.Completed)
                    {
                        // If this is an aggregated payment, create new Completed payments for each individual payment
                        if (isAggregatedPayment)
                        {
                            await CreateNewCompletedPaymentsFromAggregatedAsync(paymentId, originalReference, PaymentResult.TransactionId ?? "");
                        }
                        else
                        {
                            // Single payment: create new Completed payment and delete the Pending one
                            await CreateNewCompletedPaymentAsync(Payment, PaymentResult.TransactionId ?? "");
                            
                            // Delete the original Pending payment
                            try
                            {
                                await _paymentService.DeletePaymentAsync(paymentId);
                                _logger.LogInformation($"Deleted original pending payment {paymentId} after creating completed payment");
                            }
                            catch (Exception ex)
                            {
                                _logger.LogWarning(ex, $"Could not delete original pending payment {paymentId}");
                            }
                        }
                    }
                    
                    IsSuccess = true;
                    Message = PaymentResult.Message ?? "Thanh toán thành công!";
                }
                else
                {
                    // For failed payments, also process aggregated payments like success case
                    if (isAggregatedPayment)
                    {
                        // Parse and update individual payments to Failed, then delete aggregated payment
                        await ProcessAggregatedPaymentResultAsync(paymentId, originalReference, PaymentStatus.Failed, PaymentResult.TransactionId, PaymentResult.Message);
                        
                        IsSuccess = false;
                        Message = PaymentResult.Message ?? "Thanh toán thất bại";
                    }
                    else
                    {
                        // Single payment: update status to Failed
                        if (Payment.Status != PaymentStatus.Failed && Payment.Status != PaymentStatus.Completed)
                        {
                            Payment.Status = PaymentStatus.Failed;
                            Payment.FailureReason = PaymentResult.Message;
                            
                            await _paymentService.UpdatePaymentAsync(Payment);
                            
                            _logger.LogWarning($"Payment {paymentId} failed. Reason: {PaymentResult.Message}");
                        }
                        
                        IsSuccess = Payment.Status == PaymentStatus.Completed; // If already completed, show success
                        Message = IsSuccess ? "Thanh toán đã được xử lý trước đó" : (PaymentResult.Message ?? "Thanh toán thất bại");
                    }
                }

                return Page();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing payment callback");
                Message = $"Lỗi xử lý thanh toán: {ex.Message}";
                IsSuccess = false;
                return Page();
            }
        }

        private async Task ProcessAggregatedPaymentFromIndividualPaymentsAsync(int aggregatedPaymentId, PaymentResult paymentResult)
        {
            try
            {
                // Try to find any individual payment that references this aggregated payment
                var allPayments = await _paymentService.GetAllPaymentsAsync();
                var individualPayment = allPayments.FirstOrDefault(p => 
                    !string.IsNullOrEmpty(p.PaymentReference) && 
                    p.PaymentReference.Contains($"AggregatedRef_{aggregatedPaymentId}_"));

                if (individualPayment != null)
                {
                    // Parse PaymentReference to get all payment IDs
                    var refParts = individualPayment.PaymentReference.Replace("AggregatedRef_", "").Split('_');
                    if (refParts.Length >= 3)
                    {
                        var aggregatedIdStr = refParts[0];
                        var originalPaymentIds = refParts.Skip(1).Select(idStr => 
                            int.TryParse(idStr, out int id) ? id : (int?)null).Where(id => id.HasValue).Select(id => id!.Value).ToList();
                        
                        if (paymentResult.Success)
                        {
                            // Create new Completed payments instead of updating
                            await CreateNewCompletedPaymentsFromAggregatedAsync(
                                int.TryParse(aggregatedIdStr, out int aggId) ? aggId : 0, 
                                $"Aggregated_{string.Join("_", originalPaymentIds)}", 
                                paymentResult.TransactionId ?? "");
                            
                            IsSuccess = true;
                            Message = paymentResult.Message ?? "Thanh toán thành công!";
                        }
                        else
                        {
                            // For Failed, use existing update logic
                            await ProcessAggregatedPaymentResultAsync(null, $"Aggregated_{string.Join("_", originalPaymentIds)}", PaymentStatus.Failed, paymentResult.TransactionId, paymentResult.Message);
                            
                            IsSuccess = false;
                            Message = paymentResult.Message ?? "Thanh toán thất bại";
                        }
                    }
                    else
                    {
                        Message = "Không tìm thấy thông tin payment";
                        IsSuccess = false;
                    }
                }
                else
                {
                    Message = $"Không tìm thấy payment với ID: {aggregatedPaymentId}";
                    IsSuccess = false;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error processing aggregated payment from individual payments for ID {aggregatedPaymentId}");
                Message = $"Lỗi xử lý thanh toán: {ex.Message}";
                IsSuccess = false;
            }
        }

        private async Task CreateNewCompletedPaymentAsync(Payment originalPayment, string transactionId)
        {
            try
            {
                // Create new payment record with Completed status
                var newPayment = new Payment
                {
                    UserId = originalPayment.UserId,
                    ExpenseId = originalPayment.ExpenseId,
                    Amount = originalPayment.Amount,
                    PaymentMethod = originalPayment.PaymentMethod,
                    Status = PaymentStatus.Completed,
                    TransactionId = transactionId,
                    PaymentDate = DateTime.UtcNow,
                    CompletedAt = DateTime.UtcNow,
                    Description = originalPayment.Description ?? $"Payment completed for expense",
                    PaymentReference = $"VNPay_{transactionId}",
                    Notes = $"Completed payment (original PaymentId: {originalPayment.PaymentId})"
                };

                var createdPayment = await _paymentService.CreatePaymentAsync(newPayment);
                // Override the Pending status that CreatePaymentAsync sets
                createdPayment.Status = PaymentStatus.Completed;
                createdPayment.CompletedAt = DateTime.UtcNow;
                await _paymentService.UpdatePaymentAsync(createdPayment);

                _logger.LogInformation($"Created new completed payment {createdPayment.PaymentId} for original payment {originalPayment.PaymentId}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error creating new completed payment for original payment {originalPayment.PaymentId}");
                throw;
            }
        }

        private async Task CreateNewCompletedPaymentsFromAggregatedAsync(
            int aggregatedPaymentId, 
            string originalReference, 
            string transactionId)
        {
            try
            {
                // Parse Payment IDs from PaymentReference: "Aggregated_1_2_3"
                var paymentIdStrings = originalReference.Replace("Aggregated_", "").Split('_', StringSplitOptions.RemoveEmptyEntries);
                var originalPaymentIds = new List<int>();
                
                foreach (var idStr in paymentIdStrings)
                {
                    if (int.TryParse(idStr, out int originalPaymentId))
                    {
                        originalPaymentIds.Add(originalPaymentId);
                    }
                }
                
                // Create new Completed payment for each original Pending payment
                foreach (var originalPaymentId in originalPaymentIds)
                {
                    try
                    {
                        var originalPayment = await _paymentService.GetPaymentByIdAsync(originalPaymentId);
                        if (originalPayment != null && originalPayment.Status != PaymentStatus.Completed)
                        {
                            // Create new Completed payment
                            var newPayment = new Payment
                            {
                                UserId = originalPayment.UserId,
                                ExpenseId = originalPayment.ExpenseId,
                                Amount = originalPayment.Amount,
                                PaymentMethod = originalPayment.PaymentMethod,
                                Status = PaymentStatus.Completed,
                                TransactionId = transactionId,
                                PaymentDate = DateTime.UtcNow,
                                CompletedAt = DateTime.UtcNow,
                                Description = originalPayment.Description ?? $"Payment completed for expense",
                                PaymentReference = $"VNPay_{transactionId}",
                                Notes = $"Completed via aggregated payment #{aggregatedPaymentId} (original PaymentId: {originalPaymentId})"
                            };

                            var createdPayment = await _paymentService.CreatePaymentAsync(newPayment);
                            // Override the Pending status that CreatePaymentAsync sets
                            createdPayment.Status = PaymentStatus.Completed;
                            createdPayment.CompletedAt = DateTime.UtcNow;
                            await _paymentService.UpdatePaymentAsync(createdPayment);

                            // Delete the original Pending payment
                            try
                            {
                                await _paymentService.DeletePaymentAsync(originalPaymentId);
                                _logger.LogInformation($"Deleted original pending payment {originalPaymentId} after creating completed payment {createdPayment.PaymentId}");
                            }
                            catch (Exception ex)
                            {
                                _logger.LogWarning(ex, $"Could not delete original pending payment {originalPaymentId}");
                            }

                            _logger.LogInformation($"Created new completed payment {createdPayment.PaymentId} for original payment {originalPaymentId}");
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, $"Error creating completed payment for original payment {originalPaymentId}");
                    }
                }
                
                _logger.LogInformation($"Created {originalPaymentIds.Count} new completed payments for aggregated payment {aggregatedPaymentId}");
                
                // Delete the aggregated payment if it still exists
                if (await _paymentService.GetPaymentByIdAsync(aggregatedPaymentId) != null)
                {
                    try
                    {
                        await _paymentService.DeletePaymentAsync(aggregatedPaymentId);
                        _logger.LogInformation($"Deleted aggregated payment {aggregatedPaymentId}");
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, $"Could not delete aggregated payment {aggregatedPaymentId}");
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error creating completed payments from aggregated payment {aggregatedPaymentId}");
            }
        }

        private async Task ProcessAggregatedPaymentResultAsync(
            int? aggregatedPaymentId, 
            string originalReference, 
            PaymentStatus targetStatus, 
            string? transactionId, 
            string? failureReason)
        {
            try
            {
                // Parse Payment IDs from PaymentReference: "Aggregated_1_2_3"
                var paymentIdStrings = originalReference.Replace("Aggregated_", "").Split('_', StringSplitOptions.RemoveEmptyEntries);
                var originalPaymentIds = new List<int>();
                
                foreach (var idStr in paymentIdStrings)
                {
                    if (int.TryParse(idStr, out int originalPaymentId))
                    {
                        originalPaymentIds.Add(originalPaymentId);
                    }
                }
                
                if (targetStatus == PaymentStatus.Completed)
                {
                    // Create new Completed payments instead of updating
                    await CreateNewCompletedPaymentsFromAggregatedAsync(
                        aggregatedPaymentId ?? 0, 
                        originalReference, 
                        transactionId ?? "");
                }
                else
                {
                    // For Failed status, still update (don't create new records for failures)
                    foreach (var originalPaymentId in originalPaymentIds)
                    {
                        try
                        {
                            var originalPayment = await _paymentService.GetPaymentByIdAsync(originalPaymentId);
                            if (originalPayment != null && originalPayment.Status != PaymentStatus.Completed)
                            {
                                originalPayment.Status = targetStatus;
                                originalPayment.FailureReason = failureReason;
                                if (!string.IsNullOrEmpty(transactionId))
                                {
                                    originalPayment.TransactionId = transactionId;
                                }
                                
                                await _paymentService.UpdatePaymentAsync(originalPayment);
                                
                                _logger.LogInformation($"Original payment {originalPaymentId} marked as {targetStatus}");
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, $"Error updating original payment {originalPaymentId}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error processing aggregated payment result for payment {aggregatedPaymentId}");
            }
        }
    }
}


