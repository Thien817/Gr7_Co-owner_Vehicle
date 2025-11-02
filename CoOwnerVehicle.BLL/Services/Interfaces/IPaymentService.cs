using Co_owner_Vehicle.Models;

namespace Co_owner_Vehicle.Services.Interfaces
{
    public interface IPaymentService
    {
        Task<Payment?> GetPaymentByIdAsync(int paymentId);
        Task<List<Payment>> GetAllPaymentsAsync();
        Task<List<Payment>> GetPaymentsByUserIdAsync(int userId);
        Task<List<Payment>> GetPaymentsByExpenseIdAsync(int expenseId);
        // Task<List<Payment>> GetPaymentsByStatusAsync(PaymentStatus status); // NOT USED - Filtering done in Razor Pages
        // Task<List<Payment>> GetPaymentsByMethodAsync(PaymentMethod method); // NOT USED - Filtering done in Razor Pages
        // Task<List<Payment>> GetPaymentsByDateRangeAsync(DateTime startDate, DateTime endDate); // NOT USED - No date range filter feature
        Task<Payment> CreatePaymentAsync(Payment payment);
        Task<Payment> UpdatePaymentAsync(Payment payment);
        Task<bool> DeletePaymentAsync(int paymentId);
        // Task<bool> ProcessPaymentAsync(int paymentId); // NOT USED - Status update done directly
        // Task<bool> CompletePaymentAsync(int paymentId, string transactionId); // NOT USED - Logic creates new payment instead of updating
        // Task<bool> FailPaymentAsync(int paymentId, string failureReason); // NOT USED - Status update done directly in Callback
        // Task<bool> RefundPaymentAsync(int paymentId, string reason); // NOT USED - No refund feature yet
        
        // Payment Processing
        Task<Payment> CreatePaymentForExpenseAsync(int expenseId, int userId, decimal amount, PaymentMethod method);
        Task<List<Payment>> CreatePaymentsForExpenseSplitAsync(int expenseId);
        // Task<bool> ValidatePaymentAmountAsync(int paymentId); // NOT USED - Has bug: creates ExpenseService with null dependencies
        // Task<bool> CanUserMakePaymentAsync(int userId, decimal amount); // NOT USED - Returns true (no-op), not implemented
        
        // Outstanding & Settlements
        Task<List<Payment>> GetOutstandingPaymentsAsync(int userId);
        Task<decimal> GetOutstandingAmountAsync(int userId);
        // Task<decimal> GetOutstandingAmountByGroupAsync(int groupId); // NOT USED - Only user-level outstanding is calculated
        // Task<List<Payment>> GetPendingPaymentsAsync(int groupId); // NOT USED - Only user-level pending payments are loaded
        // Task<bool> MarkPaymentAsSettledAsync(int paymentId); // NOT USED - Logic creates new payment instead of marking
        
        // Reports
        // Task<decimal> GetTotalPaymentsByUserAsync(int userId, DateTime? startDate = null, DateTime? endDate = null); // NOT USED - No user payment report page
        // Task<decimal> GetTotalPaymentsByGroupAsync(int groupId, DateTime? startDate = null, DateTime? endDate = null); // NOT USED - No group payment report page
        // Task<Dictionary<PaymentMethod, decimal>> GetPaymentsByMethodAsync(int userId, DateTime? startDate = null, DateTime? endDate = null); // NOT USED - No payment method analytics
        // Task<List<Payment>> GetRecentPaymentsAsync(int userId, int count = 10); // NOT USED - Redundant with GetPaymentsByUserIdAsync with sorting
        Task<decimal> GetTotalRevenueAsync(DateTime? startDate = null, DateTime? endDate = null);
        
        // Payment Methods
        Task<List<PaymentMethod>> GetAllPaymentMethodsAsync();
    }
}
