using Microsoft.EntityFrameworkCore;
using TourBooking.Api.Data;
using TourBooking.Api.DTOs;
using TourBooking.Api.Models;

namespace TourBooking.Api.Services;

public class TourService
{
    private readonly AppDbContext _db;
    private readonly IWebHostEnvironment _env;

    private static readonly HashSet<string> AllowedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".png", ".webp", ".svg" };

    public TourService(AppDbContext db, IWebHostEnvironment env)
    {
        _db = db;
        _env = env;
    }

    // ==================== DESTINATIONS ====================
    public async Task<List<DestinationDto>> GetDestinationsAsync(bool activeOnly = true)
    {
        var query = _db.Destinations.AsNoTracking().Include(d => d.Tours).AsQueryable();
        if (activeOnly) query = query.Where(d => d.IsActive);

        return await query
            .OrderBy(d => d.Name)
            .Select(d => new DestinationDto(
                d.Id, d.Name, d.Slug, d.Region, d.Description, d.ImageUrl, d.IsActive,
                d.Tours.Count(t => t.Status == "ACTIVE")))
            .ToListAsync();
    }

    public async Task<DestinationDto> CreateDestinationAsync(DestinationUpsertRequest req)
    {
        var slug = TextHelper.Slugify(req.Name);
        if (await _db.Destinations.AnyAsync(d => d.Slug == slug))
            slug = $"{slug}-{DateTimeOffset.UtcNow.ToUnixTimeSeconds() % 10000}";

        var dest = new Destination
        {
            Name = req.Name.Trim(),
            Slug = slug,
            Region = req.Region.Trim(),
            Description = req.Description?.Trim(),
            ImageUrl = req.ImageUrl?.Trim(),
            IsActive = req.IsActive
        };
        _db.Destinations.Add(dest);
        await _db.SaveChangesAsync();

        return new DestinationDto(dest.Id, dest.Name, dest.Slug, dest.Region, dest.Description, dest.ImageUrl, dest.IsActive, 0);
    }

    public async Task<DestinationDto> UpdateDestinationAsync(int id, DestinationUpsertRequest req)
    {
        var dest = await _db.Destinations.Include(d => d.Tours).FirstOrDefaultAsync(d => d.Id == id)
            ?? throw new ApiException(404, "Không tìm thấy điểm đến.");

        dest.Name = req.Name.Trim();
        dest.Region = req.Region.Trim();
        dest.Description = req.Description?.Trim();
        if (!string.IsNullOrWhiteSpace(req.ImageUrl))
            dest.ImageUrl = req.ImageUrl.Trim();
        dest.IsActive = req.IsActive;

        await _db.SaveChangesAsync();
        return new DestinationDto(dest.Id, dest.Name, dest.Slug, dest.Region, dest.Description, dest.ImageUrl, dest.IsActive, dest.Tours.Count);
    }

    public async Task DeleteDestinationAsync(int id)
    {
        var dest = await _db.Destinations.Include(d => d.Tours).FirstOrDefaultAsync(d => d.Id == id)
            ?? throw new ApiException(404, "Không tìm thấy điểm đến.");

        if (dest.Tours.Any())
            throw new ApiException(400, "Không thể xóa điểm đến đang có tour liên kết.");

        _db.Destinations.Remove(dest);
        await _db.SaveChangesAsync();
    }

    // ==================== TOURS ====================
    public async Task<List<TourListItemDto>> SearchToursAsync(
        string? keyword,
        int? destinationId,
        string? region,
        decimal? minPrice,
        decimal? maxPrice,
        int? month,
        int? durationDays,
        int? minSeats,
        bool? featuredOnly,
        string? sortBy,
        bool includeInactive = false)
    {
        var today = DateTime.UtcNow.Date;
        var query = _db.Tours
            .AsNoTracking()
            .Include(t => t.Destination)
            .Include(t => t.Images)
            .Include(t => t.Departures)
            .AsQueryable();

        if (!includeInactive)
            query = query.Where(t => t.Status == "ACTIVE");

        if (destinationId.HasValue)
            query = query.Where(t => t.DestinationId == destinationId.Value);

        if (featuredOnly == true)
            query = query.Where(t => t.IsFeatured);

        if (durationDays.HasValue)
            query = query.Where(t => t.DurationDays == durationDays.Value);

        var tours = await query.ToListAsync();

        if (!string.IsNullOrWhiteSpace(region))
        {
            var r = TextHelper.NormalizeSearch(region);
            tours = tours.Where(t => TextHelper.NormalizeSearch(t.Destination.Region).Contains(r)).ToList();
        }

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = TextHelper.NormalizeSearch(keyword);
            tours = tours.Where(t =>
                TextHelper.NormalizeSearch(t.Title).Contains(kw) ||
                TextHelper.NormalizeSearch(t.Destination.Name).Contains(kw) ||
                TextHelper.NormalizeSearch(t.Code).Contains(kw) ||
                TextHelper.NormalizeSearch(t.Summary ?? "").Contains(kw)).ToList();
        }

        var result = new List<TourListItemDto>();
        foreach (var t in tours)
        {
            var openDeps = t.Departures
                .Where(d => d.DepartureDate.Date >= today && d.Status == "OPEN" && d.AvailableSeats > 0)
                .OrderBy(d => d.DepartureDate)
                .ToList();

            if (month.HasValue)
                openDeps = openDeps.Where(d => d.DepartureDate.Month == month.Value).ToList();

            if (minSeats.HasValue)
                openDeps = openDeps.Where(d => d.AvailableSeats >= minSeats.Value).ToList();

            if ((month.HasValue || minSeats.HasValue) && openDeps.Count == 0 && !includeInactive)
                continue;

            var effectivePrice = openDeps.Any() ? openDeps.Min(d => d.Price) : t.BasePrice;
            if (minPrice.HasValue && effectivePrice < minPrice.Value) continue;
            if (maxPrice.HasValue && effectivePrice > maxPrice.Value) continue;

            var primaryImage = t.Images.OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder).FirstOrDefault()?.ImageUrl;
            result.Add(new TourListItemDto(
                t.Id,
                t.Code,
                t.Title,
                t.Slug,
                t.DestinationId,
                t.Destination.Name,
                t.Destination.Region,
                t.DurationDays,
                t.DurationNights,
                t.BasePrice,
                t.DepartureLocation,
                t.Transport,
                primaryImage,
                t.ItineraryPdfUrl,
                t.AverageRating,
                t.ReviewCount,
                t.IsFeatured,
                t.Status,
                openDeps.FirstOrDefault()?.DepartureDate,
                openDeps.Any() ? openDeps.Min(d => d.Price) : t.BasePrice,
                openDeps.Sum(d => d.AvailableSeats)
            ));
        }

        return sortBy?.ToLowerInvariant() switch
        {
            "price_asc" => result.OrderBy(x => x.MinDeparturePrice ?? x.BasePrice).ToList(),
            "price_desc" => result.OrderByDescending(x => x.MinDeparturePrice ?? x.BasePrice).ToList(),
            "rating" => result.OrderByDescending(x => x.AverageRating).ThenByDescending(x => x.ReviewCount).ToList(),
            "soonest" => result.OrderBy(x => x.NextDepartureDate ?? DateTime.MaxValue).ToList(),
            _ => result.OrderByDescending(x => x.IsFeatured).ThenByDescending(x => x.AverageRating).ToList()
        };
    }

    public async Task<TourDetailDto> GetTourDetailAsync(string idOrSlug)
    {
        IQueryable<Tour> query = _db.Tours
            .AsNoTracking()
            .Include(t => t.Destination)
            .Include(t => t.Images)
            .Include(t => t.Itineraries)
            .Include(t => t.Departures)
            .Include(t => t.Reviews).ThenInclude(r => r.User);

        Tour? tour = int.TryParse(idOrSlug, out var id)
            ? await query.FirstOrDefaultAsync(t => t.Id == id)
            : await query.FirstOrDefaultAsync(t => t.Slug == idOrSlug);

        if (tour is null)
            throw new ApiException(404, "Không tìm thấy tour du lịch.");

        return new TourDetailDto(
            tour.Id,
            tour.Code,
            tour.Title,
            tour.Slug,
            tour.DestinationId,
            tour.Destination.Name,
            tour.Destination.Region,
            tour.DurationDays,
            tour.DurationNights,
            tour.BasePrice,
            tour.DepartureLocation,
            tour.Transport,
            tour.Summary,
            tour.Highlights,
            tour.IncludedServices,
            tour.ExcludedServices,
            tour.Policy,
            tour.ItineraryPdfUrl,
            tour.AverageRating,
            tour.ReviewCount,
            tour.IsFeatured,
            tour.Status,
            tour.Images.OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder)
                .Select(i => new TourImageDto(i.Id, i.ImageUrl, i.Caption, i.IsPrimary, i.SortOrder)).ToList(),
            tour.Itineraries.OrderBy(i => i.DayNumber)
                .Select(i => new TourItineraryDto(i.Id, i.DayNumber, i.Title, i.Description)).ToList(),
            tour.Departures.OrderBy(d => d.DepartureDate)
                .Select(d => new DepartureDto(d.Id, d.TourId, d.DepartureDate, d.ReturnDate, d.Price, d.MaxSeats, d.AvailableSeats, d.Status)).ToList(),
            tour.Reviews.OrderByDescending(r => r.CreatedAt)
                .Select(r => new ReviewDto(r.Id, r.TourId, r.UserId, r.User.FullName, r.Rating, r.Comment, r.CreatedAt)).ToList()
        );
    }

    public async Task<TourDetailDto> CreateTourAsync(TourUpsertRequest req)
    {
        if (!await _db.Destinations.AnyAsync(d => d.Id == req.DestinationId))
            throw new ApiException(400, "Điểm đến không tồn tại.");

        if (await _db.Tours.AnyAsync(t => t.Code == req.Code.Trim()))
            throw new ApiException(409, "Mã tour đã tồn tại.");

        var slug = TextHelper.Slugify(req.Title);
        if (await _db.Tours.AnyAsync(t => t.Slug == slug))
            slug = $"{slug}-{DateTimeOffset.UtcNow.ToUnixTimeSeconds() % 10000}";

        var tour = new Tour
        {
            DestinationId = req.DestinationId,
            Code = req.Code.Trim().ToUpperInvariant(),
            Title = req.Title.Trim(),
            Slug = slug,
            DurationDays = Math.Max(1, req.DurationDays),
            DurationNights = Math.Max(0, req.DurationNights),
            BasePrice = req.BasePrice,
            DepartureLocation = string.IsNullOrWhiteSpace(req.DepartureLocation) ? "Hà Nội" : req.DepartureLocation.Trim(),
            Transport = string.IsNullOrWhiteSpace(req.Transport) ? "Máy bay / Xe du lịch" : req.Transport.Trim(),
            Summary = req.Summary?.Trim(),
            Highlights = req.Highlights?.Trim(),
            IncludedServices = req.IncludedServices?.Trim(),
            ExcludedServices = req.ExcludedServices?.Trim(),
            Policy = req.Policy?.Trim(),
            ItineraryPdfUrl = req.ItineraryPdfUrl?.Trim(),
            IsFeatured = req.IsFeatured,
            Status = string.IsNullOrWhiteSpace(req.Status) ? "ACTIVE" : req.Status.Trim().ToUpperInvariant(),
            CreatedAt = DateTime.UtcNow
        };

        if (req.Itineraries is not null)
        {
            foreach (var item in req.Itineraries)
            {
                tour.Itineraries.Add(new TourItinerary
                {
                    DayNumber = item.DayNumber,
                    Title = item.Title.Trim(),
                    Description = item.Description.Trim()
                });
            }
        }

        _db.Tours.Add(tour);
        await _db.SaveChangesAsync();
        return await GetTourDetailAsync(tour.Id.ToString());
    }

    public async Task<TourDetailDto> UpdateTourAsync(int id, TourUpsertRequest req)
    {
        var tour = await _db.Tours
            .Include(t => t.Itineraries)
            .FirstOrDefaultAsync(t => t.Id == id)
            ?? throw new ApiException(404, "Không tìm thấy tour.");

        tour.DestinationId = req.DestinationId;
        tour.Code = req.Code.Trim().ToUpperInvariant();
        tour.Title = req.Title.Trim();
        tour.DurationDays = Math.Max(1, req.DurationDays);
        tour.DurationNights = Math.Max(0, req.DurationNights);
        tour.BasePrice = req.BasePrice;
        tour.DepartureLocation = req.DepartureLocation.Trim();
        tour.Transport = req.Transport.Trim();
        tour.Summary = req.Summary?.Trim();
        tour.Highlights = req.Highlights?.Trim();
        tour.IncludedServices = req.IncludedServices?.Trim();
        tour.ExcludedServices = req.ExcludedServices?.Trim();
        tour.Policy = req.Policy?.Trim();
        if (!string.IsNullOrWhiteSpace(req.ItineraryPdfUrl))
            tour.ItineraryPdfUrl = req.ItineraryPdfUrl.Trim();
        tour.IsFeatured = req.IsFeatured;
        tour.Status = req.Status.Trim().ToUpperInvariant();

        if (req.Itineraries is not null)
        {
            _db.TourItineraries.RemoveRange(tour.Itineraries);
            foreach (var item in req.Itineraries)
            {
                tour.Itineraries.Add(new TourItinerary
                {
                    TourId = tour.Id,
                    DayNumber = item.DayNumber,
                    Title = item.Title.Trim(),
                    Description = item.Description.Trim()
                });
            }
        }

        await _db.SaveChangesAsync();
        return await GetTourDetailAsync(tour.Id.ToString());
    }

    public async Task DeleteTourAsync(int id)
    {
        var tour = await _db.Tours.Include(t => t.Departures).ThenInclude(d => d.Bookings)
            .FirstOrDefaultAsync(t => t.Id == id)
            ?? throw new ApiException(404, "Không tìm thấy tour.");

        if (tour.Departures.Any(d => d.Bookings.Any()))
        {
            tour.Status = "INACTIVE";
            await _db.SaveChangesAsync();
            return;
        }

        _db.Tours.Remove(tour);
        await _db.SaveChangesAsync();
    }

    // ==================== FILE UPLOADS (IMAGES & PDF) ====================
    public async Task<TourImageDto> UploadTourImageAsync(int tourId, IFormFile file, string? caption, bool isPrimary)
    {
        var tour = await _db.Tours.Include(t => t.Images).FirstOrDefaultAsync(t => t.Id == tourId)
            ?? throw new ApiException(404, "Không tìm thấy tour.");

        if (file.Length == 0 || file.Length > 5 * 1024 * 1024)
            throw new ApiException(400, "Ảnh tải lên phải từ 1 byte đến tối đa 5MB.");

        var ext = Path.GetExtension(file.FileName);
        if (!AllowedImageExtensions.Contains(ext))
            throw new ApiException(400, "Chỉ hỗ trợ định dạng ảnh: .jpg, .jpeg, .png, .webp, .svg");

        var uploadsDir = Path.Combine(_env.ContentRootPath, "uploads", "images");
        Directory.CreateDirectory(uploadsDir);

        var fileName = $"tour-{tourId}-{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        var fullPath = Path.Combine(uploadsDir, fileName);
        await using (var stream = new FileStream(fullPath, FileMode.Create))
        {
            await file.CopyToAsync(stream);
        }

        if (isPrimary)
        {
            foreach (var img in tour.Images) img.IsPrimary = false;
        }

        var image = new TourImage
        {
            TourId = tourId,
            ImageUrl = $"/uploads/images/{fileName}",
            Caption = caption?.Trim() ?? tour.Title,
            IsPrimary = isPrimary || !tour.Images.Any(),
            SortOrder = tour.Images.Count + 1
        };

        _db.TourImages.Add(image);
        await _db.SaveChangesAsync();
        return new TourImageDto(image.Id, image.ImageUrl, image.Caption, image.IsPrimary, image.SortOrder);
    }

    public async Task<string> UploadTourItineraryPdfAsync(int tourId, IFormFile file)
    {
        var tour = await _db.Tours.FindAsync(tourId)
            ?? throw new ApiException(404, "Không tìm thấy tour.");

        if (file.Length == 0 || file.Length > 10 * 1024 * 1024)
            throw new ApiException(400, "File PDF lịch trình tối đa 10MB.");

        var ext = Path.GetExtension(file.FileName);
        if (!string.Equals(ext, ".pdf", StringComparison.OrdinalIgnoreCase))
            throw new ApiException(400, "Chỉ hỗ trợ định dạng file .pdf cho lịch trình.");

        var uploadsDir = Path.Combine(_env.ContentRootPath, "uploads", "itineraries");
        Directory.CreateDirectory(uploadsDir);

        var fileName = $"itinerary-tour-{tourId}-{Guid.NewGuid():N}.pdf";
        var fullPath = Path.Combine(uploadsDir, fileName);
        await using (var stream = new FileStream(fullPath, FileMode.Create))
        {
            await file.CopyToAsync(stream);
        }

        tour.ItineraryPdfUrl = $"/uploads/itineraries/{fileName}";
        await _db.SaveChangesAsync();
        return tour.ItineraryPdfUrl;
    }

    // ==================== DEPARTURES ====================
    public async Task<List<DepartureDto>> GetDeparturesAsync(int? tourId)
    {
        var query = _db.Departures.AsNoTracking().AsQueryable();
        if (tourId.HasValue) query = query.Where(d => d.TourId == tourId.Value);

        return await query.OrderBy(d => d.DepartureDate)
            .Select(d => new DepartureDto(d.Id, d.TourId, d.DepartureDate, d.ReturnDate, d.Price, d.MaxSeats, d.AvailableSeats, d.Status))
            .ToListAsync();
    }

    public async Task<DepartureDto> CreateDepartureAsync(DepartureUpsertRequest req)
    {
        if (!await _db.Tours.AnyAsync(t => t.Id == req.TourId))
            throw new ApiException(404, "Tour không tồn tại.");

        if (req.ReturnDate.Date < req.DepartureDate.Date)
            throw new ApiException(400, "Ngày về phải lớn hơn hoặc bằng ngày khởi hành.");

        var available = req.AvailableSeats ?? req.MaxSeats;
        if (available < 0 || available > req.MaxSeats)
            throw new ApiException(400, "Số chỗ còn lại không hợp lệ.");

        var dep = new Departure
        {
            TourId = req.TourId,
            DepartureDate = req.DepartureDate.Date,
            ReturnDate = req.ReturnDate.Date,
            Price = req.Price,
            MaxSeats = req.MaxSeats,
            AvailableSeats = available,
            Status = available == 0 ? "FULL" : req.Status.ToUpperInvariant()
        };

        _db.Departures.Add(dep);
        await _db.SaveChangesAsync();
        return new DepartureDto(dep.Id, dep.TourId, dep.DepartureDate, dep.ReturnDate, dep.Price, dep.MaxSeats, dep.AvailableSeats, dep.Status);
    }

    public async Task<DepartureDto> UpdateDepartureAsync(int id, DepartureUpsertRequest req)
    {
        var dep = await _db.Departures.FindAsync(id)
            ?? throw new ApiException(404, "Không tìm thấy lịch khởi hành.");

        dep.DepartureDate = req.DepartureDate.Date;
        dep.ReturnDate = req.ReturnDate.Date;
        dep.Price = req.Price;
        dep.MaxSeats = req.MaxSeats;
        if (req.AvailableSeats.HasValue)
            dep.AvailableSeats = Math.Clamp(req.AvailableSeats.Value, 0, req.MaxSeats);
        dep.Status = dep.AvailableSeats == 0 ? "FULL" : req.Status.ToUpperInvariant();

        await _db.SaveChangesAsync();
        return new DepartureDto(dep.Id, dep.TourId, dep.DepartureDate, dep.ReturnDate, dep.Price, dep.MaxSeats, dep.AvailableSeats, dep.Status);
    }

    public async Task DeleteDepartureAsync(int id)
    {
        var dep = await _db.Departures.Include(d => d.Bookings).FirstOrDefaultAsync(d => d.Id == id)
            ?? throw new ApiException(404, "Không tìm thấy lịch khởi hành.");

        if (dep.Bookings.Any())
            throw new ApiException(400, "Không thể xóa lịch khởi hành đã có khách đặt.");

        _db.Departures.Remove(dep);
        await _db.SaveChangesAsync();
    }

    // ==================== REVIEWS ====================
    public async Task<ReviewDto> CreateReviewAsync(int userId, CreateReviewRequest req)
    {
        var tour = await _db.Tours.FindAsync(req.TourId)
            ?? throw new ApiException(404, "Không tìm thấy tour.");

        var user = await _db.Users.FindAsync(userId)
            ?? throw new ApiException(404, "Không tìm thấy người dùng.");

        var review = new Review
        {
            TourId = req.TourId,
            UserId = userId,
            BookingId = req.BookingId,
            Rating = req.Rating,
            Comment = req.Comment?.Trim(),
            CreatedAt = DateTime.UtcNow
        };

        _db.Reviews.Add(review);
        await _db.SaveChangesAsync();

        var stats = await _db.Reviews
            .Where(r => r.TourId == req.TourId)
            .GroupBy(r => r.TourId)
            .Select(g => new { Avg = g.Average(x => x.Rating), Count = g.Count() })
            .FirstAsync();

        tour.AverageRating = Math.Round((decimal)stats.Avg, 2);
        tour.ReviewCount = stats.Count;
        await _db.SaveChangesAsync();

        return new ReviewDto(review.Id, review.TourId, user.Id, user.FullName, review.Rating, review.Comment, review.CreatedAt);
    }
}
