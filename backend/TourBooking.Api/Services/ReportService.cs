using System.Text;
using Microsoft.EntityFrameworkCore;
using TourBooking.Api.Data;
using TourBooking.Api.DTOs;

namespace TourBooking.Api.Services;

public class ReportService
{
    private readonly AppDbContext _db;

    public ReportService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<DashboardReportDto> GetDashboardReportAsync(DateTime? fromDate, DateTime? toDate)
    {
        var query = _db.Bookings
            .AsNoTracking()
            .Include(b => b.Payments)
            .Include(b => b.Departure).ThenInclude(d => d.Tour).ThenInclude(t => t.Destination)
            .AsQueryable();

        if (fromDate.HasValue) query = query.Where(b => b.CreatedAt >= fromDate.Value);
        if (toDate.HasValue) query = query.Where(b => b.CreatedAt <= toDate.Value.AddDays(1));

        var bookings = await query.ToListAsync();
        var revenueBookings = bookings.Where(b => b.BookingStatus is "CONFIRMED" or "COMPLETED").ToList();

        var totalRevenue = revenueBookings.Sum(b => b.FinalAmount);
        var totalBookings = bookings.Count;
        var confirmed = bookings.Count(b => b.BookingStatus is "CONFIRMED" or "COMPLETED");
        var pending = bookings.Count(b => b.BookingStatus == "PENDING");
        var cancelled = bookings.Count(b => b.BookingStatus == "CANCELLED");
        var pendingRefunds = bookings.Count(b => b.RefundStatus == "PENDING_REFUND");

        var totalCustomers = await _db.Users.CountAsync(u => u.Role == "CUSTOMER");
        var activeTours = await _db.Tours.CountAsync(t => t.Status == "ACTIVE");

        // Last 6 months stats
        var now = DateTime.UtcNow;
        var monthlyStats = new List<MonthlyStatDto>();
        for (var i = 5; i >= 0; i--)
        {
            var target = new DateTime(now.Year, now.Month, 1).AddMonths(-i);
            var label = $"T{target.Month:D2}/{target.Year}";
            var inMonth = bookings.Where(b => b.CreatedAt.Year == target.Year && b.CreatedAt.Month == target.Month).ToList();
            var rev = inMonth.Where(b => b.BookingStatus is "CONFIRMED" or "COMPLETED").Sum(b => b.FinalAmount);
            monthlyStats.Add(new MonthlyStatDto(label, inMonth.Count, rev));
        }

        var topTours = revenueBookings
            .GroupBy(b => new
            {
                TourId = b.Departure.TourId,
                TourTitle = b.Departure.Tour.Title,
                DestinationName = b.Departure.Tour.Destination.Name
            })
            .Select(g => new TopTourStatDto(
                g.Key.TourId,
                g.Key.TourTitle,
                g.Key.DestinationName,
                g.Count(),
                g.Sum(x => x.NumGuests),
                g.Sum(x => x.FinalAmount)))
            .OrderByDescending(x => x.Revenue)
            .Take(6)
            .ToList();

        return new DashboardReportDto(
            totalRevenue,
            totalBookings,
            confirmed,
            pending,
            cancelled,
            pendingRefunds,
            totalCustomers,
            activeTours,
            monthlyStats,
            topTours
        );
    }

    public async Task<byte[]> ExportBookingsCsvAsync(DateTime? fromDate, DateTime? toDate)
    {
        var query = _db.Bookings
            .AsNoTracking()
            .Include(b => b.Departure).ThenInclude(d => d.Tour).ThenInclude(t => t.Destination)
            .Include(b => b.Payments)
            .AsQueryable();

        if (fromDate.HasValue) query = query.Where(b => b.CreatedAt >= fromDate.Value);
        if (toDate.HasValue) query = query.Where(b => b.CreatedAt <= toDate.Value.AddDays(1));

        var bookings = await query.OrderByDescending(b => b.CreatedAt).ToListAsync();

        var sb = new StringBuilder();
        sb.AppendLine("MaDon,NgayDat,KhachHang,SoDienThoai,Email,Tour,DiemDen,NgayKhoiHanh,SoKhach,TongTien,GiamGia,ThanhTien,TrangThaiDon,TrangThaiHoanTien,ThanhToan");

        foreach (var b in bookings)
        {
            var payStatus = b.Payments.OrderByDescending(p => p.CreatedAt).FirstOrDefault()?.PaymentStatus ?? "PENDING";
            sb.AppendLine(string.Join(",",
                CsvEscape(b.BookingCode),
                CsvEscape(b.CreatedAt.ToString("yyyy-MM-dd HH:mm")),
                CsvEscape(b.ContactName),
                CsvEscape(b.ContactPhone),
                CsvEscape(b.ContactEmail),
                CsvEscape(b.Departure.Tour.Title),
                CsvEscape(b.Departure.Tour.Destination.Name),
                CsvEscape(b.Departure.DepartureDate.ToString("yyyy-MM-dd")),
                b.NumGuests,
                b.TotalAmount,
                b.DiscountAmount,
                b.FinalAmount,
                CsvEscape(b.BookingStatus),
                CsvEscape(b.RefundStatus),
                CsvEscape(payStatus)));
        }

        // UTF-8 with BOM for clean Excel Vietnamese rendering
        var bom = Encoding.UTF8.GetPreamble();
        var bytes = Encoding.UTF8.GetBytes(sb.ToString());
        return bom.Concat(bytes).ToArray();
    }

    private static string CsvEscape(string? val)
    {
        if (string.IsNullOrEmpty(val)) return "\"\"";
        return $"\"{val.Replace("\"", "\"\"")}\"";
    }
}
