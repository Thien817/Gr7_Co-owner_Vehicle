using Co_owner_Vehicle.Models;

namespace Co_owner_Vehicle.Services.Interfaces
{
    public interface IPaymentGatewayService
    {
        /// <summary>
        /// Tạo URL thanh toán từ payment gateway
        /// </summary>
        /// <param name="payment">Payment entity cần thanh toán</param>
        /// <param name="returnUrl">URL để redirect về sau khi thanh toán</param>
        /// <returns>URL thanh toán từ gateway</returns>
        string CreatePaymentUrl(Payment payment, string returnUrl);

        /// <summary>
        /// Xác thực callback từ payment gateway
        /// </summary>
        /// <param name="queryParams">Query parameters từ callback</param>
        /// <returns>True nếu checksum hợp lệ</returns>
        bool ValidateCallback(Dictionary<string, string> queryParams);

        /// <summary>
        /// Xử lý callback và trả về kết quả thanh toán
        /// </summary>
        /// <param name="queryParams">Query parameters từ callback</param>
        /// <returns>PaymentResult chứa thông tin kết quả thanh toán</returns>
        PaymentResult ProcessCallback(Dictionary<string, string> queryParams);
    }

    public class PaymentResult
    {
        public bool Success { get; set; }
        public string TransactionId { get; set; } = string.Empty;
        public string ResponseCode { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public DateTime TransactionDate { get; set; }
        public Dictionary<string, string> AdditionalData { get; set; } = new();
    }
}

