using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using TourBooking.Api.Data;
using TourBooking.Api.DTOs;
using TourBooking.Api.Models;

namespace TourBooking.Api.Services;

public class PaymentService
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;
    private readonly NotificationService _notifications;

    public PaymentService(AppDbContext db, IConfiguration config, NotificationService notifications)
    {
        _db = db;
        _config = config;
        _notifications = notifications;
    }

    public async Task<CreatePaymentUrlResponse> CreateVnPayUrlAsync(int bookingId, int userId, bool isAdmin, string clientIp, string? frontendBaseUrl)
    {
        var booking = await _db.Bookings
            .Include(b => b.Departure).ThenInclude(d => d.Tour)
            .FirstOrDefaultAsync(b => b.Id == bookingId)
            ?? throw new ApiException(404, "Không tìm thấy đơn đặt tour.");

        if (!isAdmin && booking.UserId != userId)
            throw new ApiException(403, "Bạn không có quyền thanh toán đơn này.");

        if (booking.BookingStatus == "CANCELLED")
            throw new ApiException(400, "Đơn đặt tour đã bị hủy, không thể thanh toán.");

        var alreadyPaid = await _db.Payments.AnyAsync(p => p.BookingId == bookingId && p.PaymentStatus == "PAID");
        if (alreadyPaid)
            throw new ApiException(400, "Đơn đặt tour này đã được thanh toán.");

        var txnRef = $"{booking.BookingCode}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
        var payment = new Payment
        {
            BookingId = booking.Id,
            PaymentMethod = "VNPAY",
            Amount = booking.FinalAmount,
            VnpTxnRef = txnRef,
            PaymentStatus = "PENDING",
            CreatedAt = DateTime.UtcNow
        };
        _db.Payments.Add(payment);
        await _db.SaveChangesAsync();

        var tmnCode = _config["VnPay:TmnCode"] ?? "DEMO_TMN_CODE";
        var hashSecret = _config["VnPay:HashSecret"] ?? "DEMO_VNPAY_SANDBOX_SECRET_KEY_2026";
        var vnpUrl = _config["VnPay:BaseUrl"] ?? "https://sandbox.vnpayment.vn/paymentv2/vpcpay.html";
        var feUrl = !string.IsNullOrWhiteSpace(frontendBaseUrl)
            ? frontendBaseUrl.TrimEnd('/')
            : (_config["Frontend:BaseUrl"] ?? "http://localhost:5173").TrimEnd('/');
        var returnUrl = _config["VnPay:ReturnUrl"];
        if (string.IsNullOrWhiteSpace(returnUrl))
            returnUrl = $"{feUrl}/payment/vnpay-return";

        var vnpParams = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["vnp_Version"] = "2.1.0",
            ["vnp_Command"] = "pay",
            ["vnp_TmnCode"] = tmnCode,
            ["vnp_Amount"] = ((long)(booking.FinalAmount * 100)).ToString(),
            ["vnp_CreateDate"] = DateTime.UtcNow.AddHours(7).ToString("yyyyMMddHHmmss"),
            ["vnp_CurrCode"] = "VND",
            ["vnp_IpAddr"] = string.IsNullOrWhiteSpace(clientIp) ? "127.0.0.1" : clientIp,
            ["vnp_Locale"] = "vn",
            ["vnp_OrderInfo"] = $"Thanh toan tour {booking.BookingCode}",
            ["vnp_OrderType"] = "other",
            ["vnp_ReturnUrl"] = returnUrl,
            ["vnp_TxnRef"] = txnRef
        };

        var queryData = BuildQueryString(vnpParams);
        var secureHash = HmacSha512(hashSecret, queryData);

        var isSimulator = string.Equals(tmnCode, "DEMO_TMN_CODE", StringComparison.OrdinalIgnoreCase);
        var finalUrl = isSimulator
            ? $"{feUrl}/vnpay-sandbox?{queryData}&vnp_SecureHash={secureHash}"
            : $"{vnpUrl}?{queryData}&vnp_SecureHash={secureHash}";

        return new CreatePaymentUrlResponse(finalUrl, txnRef, isSimulator);
    }

    public async Task<PaymentCallbackResultDto> ProcessVnPayCallbackAsync(IDictionary<string, string> queryParams)
    {
        var hashSecret = _config["VnPay:HashSecret"] ?? "DEMO_VNPAY_SANDBOX_SECRET_KEY_2026";
        if (!queryParams.TryGetValue("vnp_SecureHash", out var receivedHash) || string.IsNullOrWhiteSpace(receivedHash))
            return new PaymentCallbackResultDto(false, "Thiếu chữ ký bảo mật vnp_SecureHash.", null, null, "97", null, 0);

        var sorted = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var kv in queryParams)
        {
            if (kv.Key.StartsWith("vnp_", StringComparison.OrdinalIgnoreCase) &&
                !kv.Key.Equals("vnp_SecureHash", StringComparison.OrdinalIgnoreCase) &&
                !kv.Key.Equals("vnp_SecureHashType", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(kv.Value))
            {
                sorted[kv.Key] = kv.Value;
            }
        }

        var signData = BuildQueryString(sorted);
        var expectedHash = HmacSha512(hashSecret, signData);

        // Allow simulator callback signed with same secret
        if (!string.Equals(expectedHash, receivedHash, StringComparison.OrdinalIgnoreCase))
            return new PaymentCallbackResultDto(false, "Chữ ký giao dịch VNPay không hợp lệ (checksum mismatch).", null, null, "97", null, 0);

        var txnRef = sorted.GetValueOrDefault("vnp_TxnRef") ?? "";
        var responseCode = sorted.GetValueOrDefault("vnp_ResponseCode") ?? "99";
        var transactionNo = sorted.GetValueOrDefault("vnp_TransactionNo");
        var bankCode = sorted.GetValueOrDefault("vnp_BankCode");
        var vnpAmountRaw = sorted.GetValueOrDefault("vnp_Amount") ?? "0";
        var vnpAmount = decimal.TryParse(vnpAmountRaw, out var parsed) ? parsed / 100m : 0m;

        var payment = await _db.Payments
            .Include(p => p.Booking)
                .ThenInclude(b => b.Departure)
                    .ThenInclude(d => d.Tour)
            .FirstOrDefaultAsync(p => p.VnpTxnRef == txnRef);

        if (payment is null)
            return new PaymentCallbackResultDto(false, "Không tìm thấy giao dịch tương ứng trong hệ thống.", null, null, "01", transactionNo, vnpAmount);

        if (Math.Abs(payment.Amount - vnpAmount) > 1m)
            return new PaymentCallbackResultDto(false, "Số tiền thanh toán không khớp với giá trị đơn hàng.", payment.Booking.BookingCode, payment.BookingId, "04", transactionNo, vnpAmount);

        payment.VnpResponseCode = responseCode;
        payment.VnpTransactionNo = transactionNo;
        payment.VnpBankCode = bankCode;
        payment.RawCallbackData = signData;

        if (responseCode == "00")
        {
            var newlyPaid = payment.PaymentStatus != "PAID";
            payment.PaymentStatus = "PAID";
            payment.PaidAt ??= DateTime.UtcNow;

            if (payment.Booking.BookingStatus == "PENDING")
            {
                payment.Booking.BookingStatus = "CONFIRMED";
                payment.Booking.ExpiresAt = null;
            }

            await _db.SaveChangesAsync();

            if (newlyPaid)
                await _notifications.SendBookingConfirmationEmailAsync(payment.Booking);

            return new PaymentCallbackResultDto(
                true,
                "Thanh toán qua cổng VNPay Sandbox thành công! Đơn đặt tour của bạn đã được xác nhận.",
                payment.Booking.BookingCode,
                payment.BookingId,
                responseCode,
                transactionNo,
                payment.Amount);
        }

        payment.PaymentStatus = "FAILED";
        await _db.SaveChangesAsync();

        var errorMsg = responseCode switch
        {
            "24" => "Giao dịch bị hủy bởi khách hàng trên cổng VNPay Sandbox.",
            "51" => "Tài khoản không đủ số dư để thực hiện giao dịch.",
            "11" => "Đã hết hạn chờ thanh toán.",
            _ => $"Thanh toán không thành công (Mã lỗi VNPay: {responseCode})."
        };

        return new PaymentCallbackResultDto(false, errorMsg, payment.Booking.BookingCode, payment.BookingId, responseCode, transactionNo, payment.Amount);
    }

    public string SignParamsForSandboxSimulator(IDictionary<string, string> vnpParams)
    {
        var hashSecret = _config["VnPay:HashSecret"] ?? "DEMO_VNPAY_SANDBOX_SECRET_KEY_2026";
        var sorted = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var kv in vnpParams)
        {
            if (kv.Key.StartsWith("vnp_", StringComparison.OrdinalIgnoreCase) &&
                !kv.Key.Equals("vnp_SecureHash", StringComparison.OrdinalIgnoreCase) &&
                !kv.Key.Equals("vnp_SecureHashType", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(kv.Value))
            {
                sorted[kv.Key] = kv.Value;
            }
        }
        return HmacSha512(hashSecret, BuildQueryString(sorted));
    }

    private static string BuildQueryString(SortedDictionary<string, string> parameters)
    {
        var sb = new StringBuilder();
        foreach (var kv in parameters)
        {
            if (sb.Length > 0) sb.Append('&');
            sb.Append(WebUtility.UrlEncode(kv.Key));
            sb.Append('=');
            sb.Append(WebUtility.UrlEncode(kv.Value));
        }
        return sb.ToString();
    }

    private static string HmacSha512(string key, string inputData)
    {
        var keyBytes = Encoding.UTF8.GetBytes(key);
        var inputBytes = Encoding.UTF8.GetBytes(inputData);
        using var hmac = new HMACSHA512(keyBytes);
        var hashBytes = hmac.ComputeHash(inputBytes);
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }
}
