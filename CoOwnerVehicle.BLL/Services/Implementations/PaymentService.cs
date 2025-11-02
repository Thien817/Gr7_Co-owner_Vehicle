using Microsoft.EntityFrameworkCore;
using CoOwnerVehicle.DAL.Repositories.Interfaces;
using Co_owner_Vehicle.Models;
using Co_owner_Vehicle.Services.Interfaces;

namespace Co_owner_Vehicle.Services
{
    public class PaymentService : IPaymentService
    {
        private readonly IPaymentRepository _payments;
        private readonly IExpenseRepository _expenses;
        private readonly IExpenseService _expenseService;
        private readonly IGroupMemberRepository _groupMembers;

        public PaymentService(IPaymentRepository payments, IExpenseRepository expenses, IExpenseService expenseService, IGroupMemberRepository groupMembers)
        {
            _payments = payments;
            _expenses = expenses;
            _expenseService = expenseService;
            _groupMembers = groupMembers;
        }

        public async Task<Payment?> GetPaymentByIdAsync(int paymentId)
        {
            return await _payments.GetQueryable()
                .Include(p => p.User)
                .Include(p => p.Expense)
                .FirstOrDefaultAsync(p => p.PaymentId == paymentId);
        }

        public async Task<List<Payment>> GetAllPaymentsAsync()
        {
            return await _payments.GetQueryable()
                .Include(p => p.User)
                .Include(p => p.Expense)
                .OrderByDescending(p => p.PaymentDate)
                .ToListAsync();
        }

        public async Task<List<Payment>> GetPaymentsByUserIdAsync(int userId)
        {
            // Return payments without sorting - sorting will be handled in View layer
            return await _payments.GetQueryable()
                .Include(p => p.User)
                .Include(p => p.Expense)
                .Include(p => p.Expense!.ExpenseCategory)
                .Where(p => p.UserId == userId)
                .ToListAsync();
        }

        public async Task<List<Payment>> GetPaymentsByExpenseIdAsync(int expenseId)
        {
            return await _payments.GetQueryable()
                .Include(p => p.User)
                .Include(p => p.Expense)
                .Where(p => p.ExpenseId == expenseId)
                .OrderBy(p => p.PaymentDate)
                .ToListAsync();
        }

        // NOT USED - Filtering done in Razor Pages
        // public async Task<List<Payment>> GetPaymentsByStatusAsync(PaymentStatus status)
        // {
        //     return await _payments.GetQueryable()
        //         .Include(p => p.User)
        //         .Include(p => p.Expense)
        //         .Where(p => p.Status == status)
        //         .OrderByDescending(p => p.PaymentDate)
        //         .ToListAsync();
        // }

        // NOT USED - Filtering done in Razor Pages
        // public async Task<List<Payment>> GetPaymentsByMethodAsync(PaymentMethod method)
        // {
        //     return await _payments.GetQueryable()
        //         .Include(p => p.User)
        //         .Include(p => p.Expense)
        //         .Where(p => p.PaymentMethod == method)
        //         .OrderByDescending(p => p.PaymentDate)
        //         .ToListAsync();
        // }

        // NOT USED - No date range filter feature
        // public async Task<List<Payment>> GetPaymentsByDateRangeAsync(DateTime startDate, DateTime endDate)
        // {
        //     return await _payments.GetQueryable()
        //         .Include(p => p.User)
        //         .Include(p => p.Expense)
        //         .Where(p => p.PaymentDate >= startDate && p.PaymentDate <= endDate)
        //         .OrderByDescending(p => p.PaymentDate)
        //         .ToListAsync();
        // }

        public async Task<Payment> CreatePaymentAsync(Payment payment)
        {
            payment.Status = PaymentStatus.Pending;

            await _payments.AddAsync(payment);
            await _payments.SaveChangesAsync();
            return payment;
        }

        public async Task<Payment> UpdatePaymentAsync(Payment payment)
        {
            _payments.Update(payment);
            await _payments.SaveChangesAsync();
            return payment;
        }

        public async Task<bool> DeletePaymentAsync(int paymentId)
        {
            var payment = await _payments.GetByIdAsync(paymentId);
            if (payment == null) return false;

            _payments.Remove(payment);
            await _payments.SaveChangesAsync();
            return true;
        }

        // NOT USED - Status update done directly
        // public async Task<bool> ProcessPaymentAsync(int paymentId)
        // {
        //     var payment = await _payments.GetByIdAsync(paymentId);
        //     if (payment == null) return false;
        //
        //     payment.Status = PaymentStatus.Processing;
        //     await _payments.SaveChangesAsync();
        //     return true;
        // }

        // NOT USED - Logic creates new payment instead of updating
        // public async Task<bool> CompletePaymentAsync(int paymentId, string transactionId)
        // {
        //     var payment = await _payments.GetByIdAsync(paymentId);
        //     if (payment == null) return false;
        //
        //     payment.Status = PaymentStatus.Completed;
        //     payment.CompletedAt = DateTime.UtcNow;
        //     payment.TransactionId = transactionId;
        //     await _payments.SaveChangesAsync();
        //     return true;
        // }

        // NOT USED - Status update done directly in Callback
        // public async Task<bool> FailPaymentAsync(int paymentId, string failureReason)
        // {
        //     var payment = await _payments.GetByIdAsync(paymentId);
        //     if (payment == null) return false;
        //
        //     payment.Status = PaymentStatus.Failed;
        //     payment.FailureReason = failureReason;
        //     await _payments.SaveChangesAsync();
        //     return true;
        // }

        // NOT USED - No refund feature yet
        // public async Task<bool> RefundPaymentAsync(int paymentId, string reason)
        // {
        //     var payment = await _payments.GetByIdAsync(paymentId);
        //     if (payment == null) return false;
        //
        //     payment.Status = PaymentStatus.Refunded;
        //     payment.Notes = reason;
        //     await _payments.SaveChangesAsync();
        //     return true;
        // }

        // Payment Processing
        public async Task<Payment> CreatePaymentForExpenseAsync(int expenseId, int userId, decimal amount, PaymentMethod method)
        {
            var expense = await _expenses.GetByIdAsync(expenseId);
            if (expense == null) throw new ArgumentException("Expense not found");

            var payment = new Payment
            {
                UserId = userId,
                ExpenseId = expenseId,
                Amount = amount,
                PaymentMethod = method,
                PaymentDate = DateTime.UtcNow,
                Description = $"Payment for expense: {expense.ExpenseTitle}",
                Status = PaymentStatus.Pending
            };

            await _payments.AddAsync(payment);
            await _payments.SaveChangesAsync();
            return payment;
        }

        public async Task<List<Payment>> CreatePaymentsForExpenseSplitAsync(int expenseId)
        {
            var expense = await _expenses.GetQueryable()
                .Include(e => e.CoOwnerGroup)
                .FirstOrDefaultAsync(e => e.ExpenseId == expenseId);

            if (expense == null) return new List<Payment>();

            // Calculate split using injected ExpenseService
            var split = await _expenseService.CalculateExpenseSplitAsync(expenseId);

            var payments = new List<Payment>();
            foreach (var kvp in split)
            {
                var payment = new Payment
                {
                    UserId = kvp.Key,
                    ExpenseId = expenseId,
                    Amount = kvp.Value,
                    PaymentMethod = PaymentMethod.BankTransfer, // Default method
                    PaymentDate = DateTime.UtcNow,
                    Description = $"Split payment for expense: {expense.ExpenseTitle}",
                    Status = PaymentStatus.Pending
                };
                payments.Add(payment);
            }

            foreach (var p in payments)
            {
                await _payments.AddAsync(p);
            }
            await _payments.SaveChangesAsync();
            return payments;
        }

        // NOT USED - Has bug: creates ExpenseService with null dependencies
        // public async Task<bool> ValidatePaymentAmountAsync(int paymentId)
        // {
        //     var payment = await _payments.GetQueryable()
        //         .Include(p => p.Expense)
        //         .FirstOrDefaultAsync(p => p.PaymentId == paymentId);
        //
        //     if (payment == null) return false;
        //
        //     // Check if payment amount matches the expense split
        //     var expenseService = new ExpenseService(_expenses, null!, null!);
        //     var split = await expenseService.CalculateExpenseSplitAsync(payment.ExpenseId!.Value);
        //     
        //     return payment.ExpenseId.HasValue && split.ContainsKey(payment.UserId) && 
        //            Math.Abs(split[payment.UserId] - payment.Amount) < 0.01m;
        // }

        // NOT USED - Returns true (no-op), not implemented
        // public Task<bool> CanUserMakePaymentAsync(int userId, decimal amount)
        // {
        //     // This could be extended with credit checks, balance validation, etc.
        //     // For now, just return true
        //     return Task.FromResult(true);
        // }

        // Outstanding & Settlements
        public async Task<List<Payment>> GetOutstandingPaymentsAsync(int userId)
        {
            // Lấy tất cả approved expenses mà user thuộc về
            var userGroups = await _groupMembers.GetQueryable()
                .Where(gm => gm.UserId == userId && gm.Status == MemberStatus.Active)
                .Select(gm => gm.CoOwnerGroupId)
                .ToListAsync();

            var approvedExpenses = await _expenses.GetQueryable()
                .Where(e => userGroups.Contains(e.CoOwnerGroupId) && e.Status == ExpenseStatus.Approved)
                .ToListAsync();

            var outstandingPayments = new List<Payment>();

            foreach (var expense in approvedExpenses)
            {
                // Tính split amount của user cho expense này
                var split = await _expenseService.CalculateExpenseSplitAsync(expense.ExpenseId);
                if (!split.ContainsKey(userId)) continue;

                var userShareAmount = split[userId];

                // Lấy tổng completed payments của user cho expense này
                var completedPayments = await _payments.GetQueryable()
                    .Where(p => p.UserId == userId && 
                               p.ExpenseId == expense.ExpenseId && 
                               p.Status == PaymentStatus.Completed)
                    .SumAsync(p => p.Amount);

                var outstandingAmount = userShareAmount - completedPayments;

                if (outstandingAmount > 0)
                {
                    // Tìm Payment record Pending/Processing, hoặc tạo mới nếu chưa có
                    var existingPayment = await _payments.GetQueryable()
                        .Where(p => p.UserId == userId && 
                                   p.ExpenseId == expense.ExpenseId && 
                                   (p.Status == PaymentStatus.Pending || p.Status == PaymentStatus.Processing))
                        .FirstOrDefaultAsync();

                    if (existingPayment != null)
                    {
                        // Cập nhật Amount nếu có thay đổi
                        if (existingPayment.Amount != outstandingAmount)
                        {
                            existingPayment.Amount = outstandingAmount;
                            await _payments.SaveChangesAsync();
                        }
                        outstandingPayments.Add(existingPayment);
                    }
                    else
                    {
                        // Kiểm tra xem đã có Payment record nào cho expense này chưa (kể cả Completed)
                        var anyPayment = await _payments.GetQueryable()
                            .AnyAsync(p => p.UserId == userId && p.ExpenseId == expense.ExpenseId);
                        
                        // Chỉ tạo mới nếu chưa có Payment record nào
                        if (!anyPayment)
                        {
                            var payment = new Payment
                            {
                                UserId = userId,
                                ExpenseId = expense.ExpenseId,
                                Amount = outstandingAmount,
                                PaymentMethod = PaymentMethod.BankTransfer,
                                PaymentDate = DateTime.UtcNow,
                                Description = $"Outstanding payment for expense: {expense.ExpenseTitle}",
                                Status = PaymentStatus.Pending
                            };
                            await _payments.AddAsync(payment);
                            await _payments.SaveChangesAsync();
                            outstandingPayments.Add(payment);
                        }
                        else
                        {
                            // Nếu đã có Payment nhưng không phải Pending/Processing, tạo Payment mới cho phần còn thiếu
                            var payment = new Payment
                            {
                                UserId = userId,
                                ExpenseId = expense.ExpenseId,
                                Amount = outstandingAmount,
                                PaymentMethod = PaymentMethod.BankTransfer,
                                PaymentDate = DateTime.UtcNow,
                                Description = $"Outstanding payment for expense: {expense.ExpenseTitle}",
                                Status = PaymentStatus.Pending
                            };
                            await _payments.AddAsync(payment);
                            await _payments.SaveChangesAsync();
                            outstandingPayments.Add(payment);
                        }
                    }
                }
            }

            return outstandingPayments.OrderBy(p => p.PaymentDate).ToList();
        }

        public async Task<decimal> GetOutstandingAmountAsync(int userId)
        {
            // Tính từ approved expenses và completed payments
            var userGroups = await _groupMembers.GetQueryable()
                .Where(gm => gm.UserId == userId && gm.Status == MemberStatus.Active)
                .Select(gm => gm.CoOwnerGroupId)
                .ToListAsync();

            var approvedExpenses = await _expenses.GetQueryable()
                .Where(e => userGroups.Contains(e.CoOwnerGroupId) && e.Status == ExpenseStatus.Approved)
                .ToListAsync();

            decimal totalOutstanding = 0;

            foreach (var expense in approvedExpenses)
            {
                // Tính split amount của user cho expense này
                var split = await _expenseService.CalculateExpenseSplitAsync(expense.ExpenseId);
                if (!split.ContainsKey(userId)) continue;

                var userShareAmount = split[userId];

                // Lấy tổng completed payments của user cho expense này
                var completedPayments = await _payments.GetQueryable()
                    .Where(p => p.UserId == userId && 
                               p.ExpenseId == expense.ExpenseId && 
                               p.Status == PaymentStatus.Completed)
                    .SumAsync(p => p.Amount);

                var outstandingAmount = userShareAmount - completedPayments;
                if (outstandingAmount > 0)
                {
                    totalOutstanding += outstandingAmount;
                }
            }

            return totalOutstanding;
        }

        // NOT USED - Only user-level outstanding is calculated
        // public async Task<decimal> GetOutstandingAmountByGroupAsync(int groupId)
        // {
        //     return await _payments.GetQueryable()
        //         .Include(p => p.Expense)
        //         .Where(p => p.Expense!.CoOwnerGroupId == groupId &&
        //                    (p.Status == PaymentStatus.Pending || p.Status == PaymentStatus.Processing))
        //         .SumAsync(p => p.Amount);
        // }

        // NOT USED - Only user-level pending payments are loaded
        // public async Task<List<Payment>> GetPendingPaymentsAsync(int groupId)
        // {
        //     return await _payments.GetQueryable()
        //         .Include(p => p.User)
        //         .Include(p => p.Expense)
        //         .Where(p => p.Expense!.CoOwnerGroupId == groupId && p.Status == PaymentStatus.Pending)
        //         .OrderBy(p => p.PaymentDate)
        //         .ToListAsync();
        // }

        // NOT USED - Logic creates new payment instead of marking
        // public async Task<bool> MarkPaymentAsSettledAsync(int paymentId)
        // {
        //     var payment = await _payments.GetByIdAsync(paymentId);
        //     if (payment == null) return false;
        //
        //     payment.Status = PaymentStatus.Completed;
        //     payment.CompletedAt = DateTime.UtcNow;
        //     await _payments.SaveChangesAsync();
        //     return true;
        // }

        // Reports
        // NOT USED - No user payment report page
        // public async Task<decimal> GetTotalPaymentsByUserAsync(int userId, DateTime? startDate = null, DateTime? endDate = null)
        // {
        //     var query = _payments.GetQueryable()
        //         .Where(p => p.UserId == userId && p.Status == PaymentStatus.Completed);
        //
        //     if (startDate.HasValue)
        //         query = query.Where(p => p.PaymentDate >= startDate.Value);
        //
        //     if (endDate.HasValue)
        //         query = query.Where(p => p.PaymentDate <= endDate.Value);
        //
        //     return await query.SumAsync(p => p.Amount);
        // }

        // NOT USED - No group payment report page
        // public async Task<decimal> GetTotalPaymentsByGroupAsync(int groupId, DateTime? startDate = null, DateTime? endDate = null)
        // {
        //     var query = _payments.GetQueryable()
        //         .Include(p => p.Expense)
        //         .Where(p => p.Expense!.CoOwnerGroupId == groupId && p.Status == PaymentStatus.Completed);
        //
        //     if (startDate.HasValue)
        //         query = query.Where(p => p.PaymentDate >= startDate.Value);
        //
        //     if (endDate.HasValue)
        //         query = query.Where(p => p.PaymentDate <= endDate.Value);
        //
        //     return await query.SumAsync(p => p.Amount);
        // }

        // NOT USED - No payment method analytics
        // public async Task<Dictionary<PaymentMethod, decimal>> GetPaymentsByMethodAsync(int userId, DateTime? startDate = null, DateTime? endDate = null)
        // {
        //     var query = _payments.GetQueryable()
        //         .Where(p => p.UserId == userId && p.Status == PaymentStatus.Completed);
        //
        //     if (startDate.HasValue)
        //         query = query.Where(p => p.PaymentDate >= startDate.Value);
        //
        //     if (endDate.HasValue)
        //         query = query.Where(p => p.PaymentDate <= endDate.Value);
        //
        //     return await query
        //         .GroupBy(p => p.PaymentMethod)
        //         .ToDictionaryAsync(g => g.Key, g => g.Sum(p => p.Amount));
        // }

        // NOT USED - Redundant with GetPaymentsByUserIdAsync with sorting
        // public async Task<List<Payment>> GetRecentPaymentsAsync(int userId, int count = 10)
        // {
        //     return await _payments.GetQueryable()
        //         .Include(p => p.Expense)
        //         .Where(p => p.UserId == userId)
        //         .OrderByDescending(p => p.PaymentDate)
        //         .Take(count)
        //         .ToListAsync();
        // }

        public async Task<decimal> GetTotalRevenueAsync(DateTime? startDate = null, DateTime? endDate = null)
        {
            var query = _payments.GetQueryable()
                .Where(p => p.Status == PaymentStatus.Completed);

            if (startDate.HasValue)
                query = query.Where(p => p.PaymentDate >= startDate.Value);

            if (endDate.HasValue)
                query = query.Where(p => p.PaymentDate <= endDate.Value);

            return await query.SumAsync(p => (decimal?)p.Amount) ?? 0;
        }

        // Payment Methods
        public Task<List<PaymentMethod>> GetAllPaymentMethodsAsync()
        {
            // Call repository to get all payment methods
            var methods = _payments.GetAllPaymentMethods();
            return Task.FromResult(methods);
        }
    }
}
