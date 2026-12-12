using System.Net;
using System.Net.Mail;
using TourBooking.Api.Models;

namespace TourBooking.Api.Services;

public class NotificationService
{
    private readonly IConfiguration _config;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<NotificationService> _logger;

    public NotificationService(IConfiguration config, IWebHostEnvironment env, ILogger<NotificationService> logger)
    {
        _config = config;
        _env = env;
        _logger = logger;
    }

    public async Task SendBookingConfirmationEmailAsync(Booking booking)
    {
        var tourTitle = booking.Departure?.Tour?.Title ?? $"Lịch khởi hành #{booking.DepartureId}";
        var depDate = booking.Departure?.DepartureDate.ToString("dd/MM/yyyy") ?? "";
        var subject = $"[VietTravel] Xác nhận đặt tour thành công - Mã đơn {booking.BookingCode}";
        var body = $@"
            <div style='font-family:Arial,sans-serif;max-width:600px;margin:auto;border:1px solid #e5e7eb;border-radius:8px;padding:24px'>
                <h2 style='color:#0284c7'>Xác nhận đặt tour thành công</h2>
                <p>Xin chào <strong>{booking.ContactName}</strong>,</p>
                <p>Đơn đặt tour của bạn đã được xác nhận với thông tin chi tiết:</p>
                <ul>
                    <li><strong>Mã đơn:</strong> {booking.BookingCode}</li>
                    <li><strong>Tour:</strong> {tourTitle}</li>
                    <li><strong>Ngày khởi hành:</strong> {depDate}</li>
                    <li><strong>Số lượng khách:</strong> {booking.NumGuests} người</li>
                    <li><strong>Tổng thanh toán:</strong> {booking.FinalAmount:N0} VNĐ</li>
                </ul>
                <p>Cảm ơn bạn đã tin tưởng dịch vụ của chúng tôi. Chúc bạn có chuyến đi thật nhiều niềm vui!</p>
            </div>";

        await SendEmailAsync(booking.ContactEmail, subject, body);
    }

    public async Task SendBookingCancellationEmailAsync(Booking booking)
    {
        var refundText = booking.RefundStatus == "PENDING_REFUND"
            ? "Đơn đã thanh toán và đang ở trạng thái <strong>Chờ hoàn tiền</strong>. Quản trị viên sẽ liên hệ hoàn tiền cho bạn trong 3–5 ngày làm việc."
            : "Đơn chưa phát sinh thanh toán nên không cần xử lý hoàn tiền.";

        var subject = $"[VietTravel] Thông báo hủy đơn đặt tour - Mã đơn {booking.BookingCode}";
        var body = $@"
            <div style='font-family:Arial,sans-serif;max-width:600px;margin:auto;border:1px solid #e5e7eb;border-radius:8px;padding:24px'>
                <h2 style='color:#dc2626'>Thông báo hủy đơn đặt tour</h2>
                <p>Xin chào <strong>{booking.ContactName}</strong>,</p>
                <p>Đơn đặt tour <strong>{booking.BookingCode}</strong> đã được hủy và hệ thống đã giải phóng {booking.NumGuests} chỗ.</p>
                <p><strong>Lý do:</strong> {booking.CancelReason}</p>
                <p>{refundText}</p>
            </div>";

        await SendEmailAsync(booking.ContactEmail, subject, body);
    }

    public async Task SendDepartureReminderEmailAsync(Booking booking)
    {
        var tourTitle = booking.Departure?.Tour?.Title ?? "Tour du lịch";
        var depDate = booking.Departure?.DepartureDate.ToString("dd/MM/yyyy") ?? "";
        var subject = $"[VietTravel] Nhắc lịch khởi hành tour ngày {depDate} - Mã {booking.BookingCode}";
        var body = $@"
            <div style='font-family:Arial,sans-serif;max-width:600px;margin:auto;border:1px solid #e5e7eb;border-radius:8px;padding:24px'>
                <h2 style='color:#059669'>Nhắc lịch khởi hành sắp tới</h2>
                <p>Xin chào <strong>{booking.ContactName}</strong>,</p>
                <p>Chuyến du lịch <strong>{tourTitle}</strong> của bạn (Mã đơn: <strong>{booking.BookingCode}</strong>) sẽ khởi hành vào ngày <strong>{depDate}</strong>.</p>
                <p>Vui lòng chuẩn bị giấy tờ tùy thân (CCCD/Hộ chiếu) và có mặt trước giờ khởi hành 30 phút.</p>
            </div>";

        await SendEmailAsync(booking.ContactEmail, subject, body);
    }

    private async Task SendEmailAsync(string toEmail, string subject, string htmlBody)
    {
        var host = _config["Smtp:Host"];
        var user = _config["Smtp:Username"];
        var pass = _config["Smtp:Password"];
        var from = _config["Smtp:From"] ?? user ?? "noreply@viettravel.local";
        var port = int.TryParse(_config["Smtp:Port"], out var p) ? p : 587;

        // Always write a local audit log of emails for demonstration & offline testing
        try
        {
            var logDir = Path.Combine(_env.ContentRootPath, "logs", "emails");
            Directory.CreateDirectory(logDir);
            var safeFile = $"{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.html";
            await File.WriteAllTextAsync(Path.Combine(logDir, safeFile), $"<!-- To: {toEmail} | Subject: {subject} -->\n{htmlBody}");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unable to write local email audit log.");
        }

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(pass))
        {
            _logger.LogInformation("[Email Simulated] To={To} | Subject={Subject}", toEmail, subject);
            return;
        }

        try
        {
            using var client = new SmtpClient(host, port)
            {
                EnableSsl = true,
                Credentials = new NetworkCredential(user, pass)
            };
            using var mail = new MailMessage(from, toEmail, subject, htmlBody) { IsBodyHtml = true };
            await client.SendMailAsync(mail);
            _logger.LogInformation("[Email Sent] To={To} | Subject={Subject}", toEmail, subject);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send SMTP email to {To}", toEmail);
        }
    }
}
