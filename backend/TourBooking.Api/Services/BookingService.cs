using Microsoft.EntityFrameworkCore;
using TourBooking.Api.Data;
using TourBooking.Api.DTOs;
using TourBooking.Api.Models;

namespace TourBooking.Api.Services;

public class BookingService
{
    private readonly AppDbContext _db;
    private readonly NotificationService _notifications;
    private static readonly SemaphoreSlim SqliteFallbackLock = new(1, 1);

    public BookingService(AppDbContext db, NotificationService notifications)
    {
        _db = db;
        _notifications = notifications;
    }

    // ==================== PROMOTIONS ====================
    public async Task<List<PromotionDto>> GetPromotionsAsync(bool activeOnly = false)
    {
        var now = DateTime.UtcNow;
        var query = _db.Promotions.AsNoTracking().AsQueryable();
        if (activeOnly)
            query = query.Where(p => p.IsActive && p.StartDate <= now && p.EndDate >= now && p.UsedCount < p.UsageLimit);

        return await query.OrderByDescending(p => p.Id)
            .Select(p => ToPromotionDto(p))
            .ToListAsync();
    }

    public async Task<PromotionDto> CreatePromotionAsync(PromotionUpsertRequest req)
    {
        var code = req.Code.Trim().ToUpperInvariant();
        if (await _db.Promotions.AnyAsync(p => p.Code == code))
            throw new ApiException(409, "Mã khuyến mãi đã tồn tại.");

        var promo = new Promotion
        {
            Code = code,
            Name = req.Name.Trim(),
            Description = req.Description?.Trim(),
            DiscountType = req.DiscountType.Trim().ToUpperInvariant(),
            DiscountValue = req.DiscountValue,
            MaxDiscountAmount = req.MaxDiscountAmount,
            MinOrderAmount = req.MinOrderAmount,
            StartDate = req.StartDate,
            EndDate = req.EndDate,
            UsageLimit = req.UsageLimit,
            IsActive = req.IsActive
        };

        _db.Promotions.Add(promo);
        await _db.SaveChangesAsync();
        return ToPromotionDto(promo);
    }

    public async Task<PromotionDto> UpdatePromotionAsync(int id, PromotionUpsertRequest req)
    {
        var promo = await _db.Promotions.FindAsync(id)
            ?? throw new ApiException(404, "Không tìm thấy khuyến mãi.");

        promo.Code = req.Code.Trim().ToUpperInvariant();
        promo.Name = req.Name.Trim();
        promo.Description = req.Description?.Trim();
        promo.DiscountType = req.DiscountType.Trim().ToUpperInvariant();
        promo.DiscountValue = req.DiscountValue;
        promo.MaxDiscountAmount = req.MaxDiscountAmount;
        promo.MinOrderAmount = req.MinOrderAmount;
        promo.StartDate = req.StartDate;
        promo.EndDate = req.EndDate;
        promo.UsageLimit = req.UsageLimit;
        promo.IsActive = req.IsActive;

        await _db.SaveChangesAsync();
        return ToPromotionDto(promo);
    }

    public async Task DeletePromotionAsync(int id)
    {
        var promo = await _db.Promotions.FindAsync(id)
            ?? throw new ApiException(404, "Không tìm thấy khuyến mãi.");
        _db.Promotions.Remove(promo);
        await _db.SaveChangesAsync();
    }

    public async Task<ValidatePromotionResponse> ValidatePromotionAsync(string code, decimal orderAmount)
    {
        var normalized = code.Trim().ToUpperInvariant();
        var promo = await _db.Promotions.AsNoTracking().FirstOrDefaultAsync(p => p.Code == normalized);
        var now = DateTime.UtcNow;

        if (promo is null || !promo.IsActive)
            return new ValidatePromotionResponse(false, "Mã khuyến mãi không tồn tại hoặc đã ngừng áp dụng.", 0, orderAmount, null);

        if (now < promo.StartDate || now > promo.EndDate)
            return new ValidatePromotionResponse(false, "Mã khuyến mãi đã hết hạn hoặc chưa đến thời gian áp dụng.", 0, orderAmount, ToPromotionDto(promo));

        if (promo.UsedCount >= promo.UsageLimit)
            return new ValidatePromotionResponse(false, "Mã khuyến mãi đã hết lượt sử dụng.", 0, orderAmount, ToPromotionDto(promo));

        if (orderAmount < promo.MinOrderAmount)
            return new ValidatePromotionResponse(false, $"Đơn tối thiểu {promo.MinOrderAmount:N0} VNĐ mới áp dụng được mã này.", 0, orderAmount, ToPromotionDto(promo));

        var discount = CalculateDiscount(promo, orderAmount);
        return new ValidatePromotionResponse(true, "Áp dụng mã khuyến mãi thành công!", discount, Math.Max(0, orderAmount - discount), ToPromotionDto(promo));
    }

    // ==================== CREATE BOOKING (CONCURRENCY-SAFE OVERBOOKING PREVENTION - PI 3.4) ====================
    public async Task<BookingDto> CreateBookingAsync(int userId, CreateBookingRequest req)
    {
        if (req.NumGuests <= 0)
            throw new ApiException(400, "Số lượng khách phải lớn hơn 0.");

        var isSqlite = _db.Database.ProviderName?.Contains("Sqlite", StringComparison.OrdinalIgnoreCase) == true;
        if (isSqlite) await SqliteFallbackLock.WaitAsync();

        try
        {
            await using var tx = await _db.Database.BeginTransactionAsync();

            // 1. Atomic conditional seat reservation:
            // MySQL InnoDB acquires an exclusive row lock on the departure row during UPDATE.
            // Multiple concurrent requests cannot reduce available_seats below 0.
            var affected = await _db.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE departures
                SET available_seats = available_seats - {req.NumGuests},
                    status = CASE WHEN available_seats - {req.NumGuests} = 0 THEN 'FULL' ELSE 'OPEN' END
                WHERE id = {req.DepartureId}
                  AND status = 'OPEN'
                  AND available_seats >= {req.NumGuests}");

            if (affected == 0)
            {
                await tx.RollbackAsync();
                var depCheck = await _db.Departures.AsNoTracking().FirstOrDefaultAsync(d => d.Id == req.DepartureId);
                if (depCheck is null)
                    throw new ApiException(404, "Lịch khởi hành không tồn tại.");
                throw new ApiException(409, $"Rất tiếc, lịch khởi hành này chỉ còn {depCheck.AvailableSeats} chỗ trống (không đủ cho {req.NumGuests} khách).");
            }

            var departure = await _db.Departures
                .Include(d => d.Tour)
                .FirstAsync(d => d.Id == req.DepartureId);

            if (departure.DepartureDate.Date < DateTime.UtcNow.Date)
            {
                await tx.RollbackAsync();
                throw new ApiException(400, "Không thể đặt lịch khởi hành đã qua ngày.");
            }

            var totalAmount = departure.Price * req.NumGuests;
            decimal discountAmount = 0;
            int? promotionId = null;

            // 2. Atomic promotion claim if provided
            if (!string.IsNullOrWhiteSpace(req.PromotionCode))
            {
                var promoCode = req.PromotionCode.Trim().ToUpperInvariant();
                var now = DateTime.UtcNow;
                var promo = await _db.Promotions.FirstOrDefaultAsync(p => p.Code == promoCode);
                if (promo is null || !promo.IsActive || now < promo.StartDate || now > promo.EndDate)
                {
                    await tx.RollbackAsync();
                    throw new ApiException(400, "Mã khuyến mãi không hợp lệ hoặc đã hết hạn.");
                }

                if (totalAmount < promo.MinOrderAmount)
                {
                    await tx.RollbackAsync();
                    throw new ApiException(400, $"Đơn hàng cần tối thiểu {promo.MinOrderAmount:N0} VNĐ để dùng mã {promo.Code}.");
                }

                var promoAffected = await _db.Database.ExecuteSqlInterpolatedAsync($@"
                    UPDATE promotions
                    SET used_count = used_count + 1
                    WHERE id = {promo.Id} AND used_count < usage_limit AND is_active = 1");

                if (promoAffected == 0)
                {
                    await tx.RollbackAsync();
                    throw new ApiException(409, "Mã khuyến mãi vừa hết lượt sử dụng.");
                }

                promotionId = promo.Id;
                discountAmount = CalculateDiscount(promo, totalAmount);
            }

            var finalAmount = Math.Max(0, totalAmount - discountAmount);
            var bookingCode = $"BK{DateTime.UtcNow:yyyyMMddHHmmss}{Random.Shared.Next(100, 999)}";

            var booking = new Booking
            {
                BookingCode = bookingCode,
                UserId = userId,
                DepartureId = req.DepartureId,
                PromotionId = promotionId,
                NumGuests = req.NumGuests,
                UnitPrice = departure.Price,
                TotalAmount = totalAmount,
                DiscountAmount = discountAmount,
                FinalAmount = finalAmount,
                ContactName = req.ContactName.Trim(),
                ContactPhone = req.ContactPhone.Trim(),
                ContactEmail = req.ContactEmail.Trim(),
                Note = req.Note?.Trim(),
                BookingStatus = "PENDING",
                RefundStatus = "NONE",
                ExpiresAt = DateTime.UtcNow.AddMinutes(15),
                CreatedAt = DateTime.UtcNow
            };

            _db.Bookings.Add(booking);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return await GetBookingByIdAsync(booking.Id, userId, isAdmin: true);
        }
        finally
        {
            if (isSqlite) SqliteFallbackLock.Release();
        }
    }

    // ==================== CANCEL BOOKING + RELEASE SEATS + REFUND STATUS ====================
    public async Task<BookingDto> CancelBookingAsync(int bookingId, int actorUserId, bool isAdmin, string? reason)
    {
        var isSqlite = _db.Database.ProviderName?.Contains("Sqlite", StringComparison.OrdinalIgnoreCase) == true;
        if (isSqlite) await SqliteFallbackLock.WaitAsync();

        try
        {
            await using var tx = await _db.Database.BeginTransactionAsync();

            var booking = await _db.Bookings
                .Include(b => b.Payments)
                .Include(b => b.Departure).ThenInclude(d => d.Tour)
                .FirstOrDefaultAsync(b => b.Id == bookingId)
                ?? throw new ApiException(404, "Không tìm thấy đơn đặt tour.");

            if (!isAdmin && booking.UserId != actorUserId)
                throw new ApiException(403, "Bạn không có quyền hủy đơn đặt tour này.");

            if (booking.BookingStatus == "CANCELLED")
                throw new ApiException(400, "Đơn đặt tour này đã được hủy trước đó.");

            if (booking.BookingStatus == "COMPLETED")
                throw new ApiException(400, "Không thể hủy tour đã hoàn thành.");

            // Release seats back safely
            await _db.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE departures
                SET available_seats = CASE
                        WHEN available_seats + {booking.NumGuests} > max_seats THEN max_seats
                        ELSE available_seats + {booking.NumGuests}
                    END,
                    status = 'OPEN'
                WHERE id = {booking.DepartureId}");

            var hasPaidPayment = booking.Payments.Any(p => p.PaymentStatus == "PAID");

            booking.BookingStatus = "CANCELLED";
            booking.RefundStatus = hasPaidPayment ? "PENDING_REFUND" : "NONE";
            booking.CancelReason = string.IsNullOrWhiteSpace(reason) ? (isAdmin ? "Quản trị viên hủy đơn" : "Khách hàng yêu cầu hủy") : reason.Trim();
            booking.CancelledAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            await _notifications.SendBookingCancellationEmailAsync(booking);
            return await GetBookingByIdAsync(booking.Id, actorUserId, isAdmin: true);
        }
        finally
        {
            if (isSqlite) SqliteFallbackLock.Release();
        }
    }

    public async Task<BookingDto> ConfirmBookingAsync(int bookingId)
    {
        var booking = await _db.Bookings
            .Include(b => b.Departure).ThenInclude(d => d.Tour)
            .FirstOrDefaultAsync(b => b.Id == bookingId)
            ?? throw new ApiException(404, "Không tìm thấy đơn đặt tour.");

        if (booking.BookingStatus == "CANCELLED")
            throw new ApiException(400, "Không thể xác nhận đơn đã bị hủy.");

        booking.BookingStatus = "CONFIRMED";
        booking.ExpiresAt = null;
        await _db.SaveChangesAsync();

        await _notifications.SendBookingConfirmationEmailAsync(booking);
        return await GetBookingByIdAsync(booking.Id, booking.UserId, isAdmin: true);
    }

    public async Task<BookingDto> UpdateRefundStatusAsync(int bookingId, string refundStatus)
    {
        var booking = await _db.Bookings.FindAsync(bookingId)
            ?? throw new ApiException(404, "Không tìm thấy đơn đặt tour.");

        var normalized = refundStatus.Trim().ToUpperInvariant();
        if (normalized != "NONE" && normalized != "PENDING_REFUND" && normalized != "REFUNDED")
            throw new ApiException(400, "Trạng thái hoàn tiền chỉ hỗ trợ: NONE, PENDING_REFUND, REFUNDED.");

        if (booking.BookingStatus != "CANCELLED")
            throw new ApiException(400, "Chỉ cập nhật trạng thái hoàn tiền cho đơn đã hủy.");

        booking.RefundStatus = normalized;
        await _db.SaveChangesAsync();

        return await GetBookingByIdAsync(booking.Id, booking.UserId, isAdmin: true);
    }

    public async Task<BookingDto> UpdatePaymentStatusByAdminAsync(int bookingId, string paymentStatus)
    {
        var booking = await _db.Bookings
            .Include(b => b.Payments)
            .Include(b => b.Departure).ThenInclude(d => d.Tour)
            .FirstOrDefaultAsync(b => b.Id == bookingId)
            ?? throw new ApiException(404, "Không tìm thấy đơn đặt tour.");

        var normalized = paymentStatus.Trim().ToUpperInvariant();
        if (normalized != "PENDING" && normalized != "PAID" && normalized != "FAILED")
            throw new ApiException(400, "Trạng thái thanh toán không hợp lệ.");

        var payment = booking.Payments.OrderByDescending(p => p.CreatedAt).FirstOrDefault();
        if (payment is null)
        {
            payment = new Payment
            {
                BookingId = booking.Id,
                PaymentMethod = "MANUAL",
                Amount = booking.FinalAmount,
                VnpTxnRef = $"ADM{DateTime.UtcNow:yyyyMMddHHmmss}{booking.Id}",
                PaymentStatus = normalized,
                PaidAt = normalized == "PAID" ? DateTime.UtcNow : null,
                CreatedAt = DateTime.UtcNow
            };
            _db.Payments.Add(payment);
        }
        else
        {
            payment.PaymentStatus = normalized;
            if (normalized == "PAID") payment.PaidAt ??= DateTime.UtcNow;
        }

        if (normalized == "PAID" && booking.BookingStatus == "PENDING")
        {
            booking.BookingStatus = "CONFIRMED";
            booking.ExpiresAt = null;
            await _notifications.SendBookingConfirmationEmailAsync(booking);
        }

        await _db.SaveChangesAsync();
        return await GetBookingByIdAsync(booking.Id, booking.UserId, isAdmin: true);
    }

    // ==================== QUERIES ====================
    public async Task<BookingDto> GetBookingByIdAsync(int bookingId, int actorUserId, bool isAdmin)
    {
        var booking = await BaseBookingQuery().FirstOrDefaultAsync(b => b.Id == bookingId)
            ?? throw new ApiException(404, "Không tìm thấy đơn đặt tour.");

        if (!isAdmin && booking.UserId != actorUserId)
            throw new ApiException(403, "Bạn không có quyền xem đơn đặt tour này.");

        return ToBookingDto(booking);
    }

    public async Task<List<BookingDto>> GetMyBookingsAsync(int userId)
    {
        var list = await BaseBookingQuery()
            .Where(b => b.UserId == userId)
            .OrderByDescending(b => b.CreatedAt)
            .ToListAsync();
        return list.Select(ToBookingDto).ToList();
    }

    public async Task<List<BookingDto>> GetAllBookingsAsync(string? status, string? refundStatus, string? keyword)
    {
        var query = BaseBookingQuery();

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(b => b.BookingStatus == status.ToUpperInvariant());

        if (!string.IsNullOrWhiteSpace(refundStatus))
            query = query.Where(b => b.RefundStatus == refundStatus.ToUpperInvariant());

        var list = await query.OrderByDescending(b => b.CreatedAt).ToListAsync();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = TextHelper.NormalizeSearch(keyword);
            list = list.Where(b =>
                b.BookingCode.ToLowerInvariant().Contains(kw) ||
                TextHelper.NormalizeSearch(b.ContactName).Contains(kw) ||
                b.ContactPhone.Contains(kw) ||
                TextHelper.NormalizeSearch(b.Departure.Tour.Title).Contains(kw)).ToList();
        }

        return list.Select(ToBookingDto).ToList();
    }

    public async Task<int> ReleaseExpiredPendingBookingsAsync()
    {
        var now = DateTime.UtcNow;
        var expiredIds = await _db.Bookings
            .Where(b => b.BookingStatus == "PENDING" && b.ExpiresAt != null && b.ExpiresAt < now)
            .Select(b => b.Id)
            .ToListAsync();

        var count = 0;
        foreach (var id in expiredIds)
        {
            try
            {
                await CancelBookingAsync(id, 0, isAdmin: true, "Tự động hủy do quá thời hạn thanh toán (15 phút)");
                count++;
            }
            catch
            {
                // Ignore race condition if booking was just paid
            }
        }
        return count;
    }

    private IQueryable<Booking> BaseBookingQuery() =>
        _db.Bookings
            .AsNoTracking()
            .Include(b => b.User)
            .Include(b => b.Payments)
            .Include(b => b.Departure)
                .ThenInclude(d => d.Tour)
                    .ThenInclude(t => t.Destination)
            .Include(b => b.Departure)
                .ThenInclude(d => d.Tour)
                    .ThenInclude(t => t.Images);

    private static decimal CalculateDiscount(Promotion promo, decimal orderAmount)
    {
        decimal discount = promo.DiscountType == "PERCENT"
            ? Math.Round(orderAmount * promo.DiscountValue / 100m, 0)
            : promo.DiscountValue;

        if (promo.MaxDiscountAmount.HasValue && discount > promo.MaxDiscountAmount.Value)
            discount = promo.MaxDiscountAmount.Value;

        return Math.Min(discount, orderAmount);
    }

    private static PromotionDto ToPromotionDto(Promotion p) =>
        new(p.Id, p.Code, p.Name, p.Description, p.DiscountType, p.DiscountValue,
            p.MaxDiscountAmount, p.MinOrderAmount, p.StartDate, p.EndDate, p.UsageLimit, p.UsedCount, p.IsActive);

    public static BookingDto ToBookingDto(Booking b)
    {
        var latestPayment = b.Payments.OrderByDescending(p => p.CreatedAt).FirstOrDefault();
        var tour = b.Departure.Tour;
        var primaryImage = tour.Images.OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder).FirstOrDefault()?.ImageUrl;

        return new BookingDto(
            b.Id,
            b.BookingCode,
            b.UserId,
            b.User?.FullName ?? b.ContactName,
            b.DepartureId,
            tour.Id,
            tour.Title,
            tour.Slug,
            tour.Destination?.Name ?? "",
            primaryImage,
            tour.ItineraryPdfUrl,
            b.Departure.DepartureDate,
            b.Departure.ReturnDate,
            b.NumGuests,
            b.UnitPrice,
            b.TotalAmount,
            b.DiscountAmount,
            b.FinalAmount,
            b.ContactName,
            b.ContactPhone,
            b.ContactEmail,
            b.Note,
            b.BookingStatus,
            b.RefundStatus,
            b.CancelReason,
            b.CancelledAt,
            b.ExpiresAt,
            b.CreatedAt,
            latestPayment is null
                ? null
                : new PaymentSummaryDto(
                    latestPayment.Id,
                    latestPayment.PaymentMethod,
                    latestPayment.Amount,
                    latestPayment.VnpTxnRef,
                    latestPayment.VnpTransactionNo,
                    latestPayment.VnpBankCode,
                    latestPayment.VnpResponseCode,
                    latestPayment.PaymentStatus,
                    latestPayment.PaidAt)
        );
    }
}
