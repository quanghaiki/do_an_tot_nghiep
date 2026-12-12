using System.ComponentModel.DataAnnotations;

namespace TourBooking.Api.DTOs;

// ==================== AUTH ====================
public record RegisterRequest(
    [Required, MaxLength(150)] string FullName,
    [Required, EmailAddress, MaxLength(150)] string Email,
    [Required, MinLength(6)] string Password,
    [Required, MaxLength(20)] string Phone,
    string? Address
);

public record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Password
);

public record AuthResponse(
    string Token,
    UserDto User
);

public record UserDto(
    int Id,
    string FullName,
    string Email,
    string Phone,
    string? Address,
    string Role,
    bool IsActive,
    DateTime CreatedAt
);

public record UpdateUserRoleRequest(
    [Required] string Role,
    bool IsActive
);

// ==================== DESTINATIONS ====================
public record DestinationDto(
    int Id,
    string Name,
    string Slug,
    string Region,
    string? Description,
    string? ImageUrl,
    bool IsActive,
    int TourCount
);

public record DestinationUpsertRequest(
    [Required, MaxLength(120)] string Name,
    [Required, MaxLength(50)] string Region,
    string? Description,
    string? ImageUrl,
    bool IsActive = true
);

// ==================== TOURS & DEPARTURES ====================
public record TourListItemDto(
    int Id,
    string Code,
    string Title,
    string Slug,
    int DestinationId,
    string DestinationName,
    string Region,
    int DurationDays,
    int DurationNights,
    decimal BasePrice,
    string DepartureLocation,
    string Transport,
    string? PrimaryImageUrl,
    string? ItineraryPdfUrl,
    decimal AverageRating,
    int ReviewCount,
    bool IsFeatured,
    string Status,
    DateTime? NextDepartureDate,
    decimal? MinDeparturePrice,
    int TotalAvailableSeats
);

public record TourImageDto(int Id, string ImageUrl, string? Caption, bool IsPrimary, int SortOrder);
public record TourItineraryDto(int Id, int DayNumber, string Title, string Description);
public record DepartureDto(
    int Id,
    int TourId,
    DateTime DepartureDate,
    DateTime ReturnDate,
    decimal Price,
    int MaxSeats,
    int AvailableSeats,
    string Status
);

public record ReviewDto(
    int Id,
    int TourId,
    int UserId,
    string UserName,
    int Rating,
    string? Comment,
    DateTime CreatedAt
);

public record TourDetailDto(
    int Id,
    string Code,
    string Title,
    string Slug,
    int DestinationId,
    string DestinationName,
    string Region,
    int DurationDays,
    int DurationNights,
    decimal BasePrice,
    string DepartureLocation,
    string Transport,
    string? Summary,
    string? Highlights,
    string? IncludedServices,
    string? ExcludedServices,
    string? Policy,
    string? ItineraryPdfUrl,
    decimal AverageRating,
    int ReviewCount,
    bool IsFeatured,
    string Status,
    List<TourImageDto> Images,
    List<TourItineraryDto> Itineraries,
    List<DepartureDto> Departures,
    List<ReviewDto> Reviews
);

public record TourItineraryInput(int DayNumber, string Title, string Description);

public record TourUpsertRequest(
    [Required] int DestinationId,
    [Required, MaxLength(40)] string Code,
    [Required, MaxLength(255)] string Title,
    int DurationDays,
    int DurationNights,
    decimal BasePrice,
    string DepartureLocation,
    string Transport,
    string? Summary,
    string? Highlights,
    string? IncludedServices,
    string? ExcludedServices,
    string? Policy,
    string? ItineraryPdfUrl,
    bool IsFeatured,
    string Status,
    List<TourItineraryInput>? Itineraries
);

public record DepartureUpsertRequest(
    [Required] int TourId,
    [Required] DateTime DepartureDate,
    [Required] DateTime ReturnDate,
    [Range(0, double.MaxValue)] decimal Price,
    [Range(1, 500)] int MaxSeats,
    int? AvailableSeats,
    string Status = "OPEN"
);

// ==================== PROMOTIONS ====================
public record PromotionDto(
    int Id,
    string Code,
    string Name,
    string? Description,
    string DiscountType,
    decimal DiscountValue,
    decimal? MaxDiscountAmount,
    decimal MinOrderAmount,
    DateTime StartDate,
    DateTime EndDate,
    int UsageLimit,
    int UsedCount,
    bool IsActive
);

public record PromotionUpsertRequest(
    [Required, MaxLength(50)] string Code,
    [Required, MaxLength(150)] string Name,
    string? Description,
    [Required] string DiscountType,
    decimal DiscountValue,
    decimal? MaxDiscountAmount,
    decimal MinOrderAmount,
    DateTime StartDate,
    DateTime EndDate,
    int UsageLimit,
    bool IsActive = true
);

public record ValidatePromotionResponse(
    bool IsValid,
    string Message,
    decimal DiscountAmount,
    decimal FinalAmount,
    PromotionDto? Promotion
);

// ==================== BOOKINGS & PAYMENTS ====================
public record CreateBookingRequest(
    [Required] int DepartureId,
    [Range(1, 50)] int NumGuests,
    string? PromotionCode,
    [Required, MaxLength(150)] string ContactName,
    [Required, MaxLength(20)] string ContactPhone,
    [Required, EmailAddress, MaxLength(150)] string ContactEmail,
    string? Note
);

public record PaymentSummaryDto(
    int Id,
    string PaymentMethod,
    decimal Amount,
    string VnpTxnRef,
    string? VnpTransactionNo,
    string? VnpBankCode,
    string? VnpResponseCode,
    string PaymentStatus,
    DateTime? PaidAt
);

public record BookingDto(
    int Id,
    string BookingCode,
    int UserId,
    string UserName,
    int DepartureId,
    int TourId,
    string TourTitle,
    string TourSlug,
    string DestinationName,
    string? TourImageUrl,
    string? ItineraryPdfUrl,
    DateTime DepartureDate,
    DateTime ReturnDate,
    int NumGuests,
    decimal UnitPrice,
    decimal TotalAmount,
    decimal DiscountAmount,
    decimal FinalAmount,
    string ContactName,
    string ContactPhone,
    string ContactEmail,
    string? Note,
    string BookingStatus,
    string RefundStatus,
    string? CancelReason,
    DateTime? CancelledAt,
    DateTime? ExpiresAt,
    DateTime CreatedAt,
    PaymentSummaryDto? LatestPayment
);

public record CancelBookingRequest(string? Reason);
public record UpdateRefundStatusRequest([Required] string RefundStatus);
public record UpdatePaymentStatusRequest([Required] string PaymentStatus);

public record CreatePaymentUrlResponse(
    string PaymentUrl,
    string VnpTxnRef,
    bool IsLocalSandboxSimulator
);

public record PaymentCallbackResultDto(
    bool Success,
    string Message,
    string? BookingCode,
    int? BookingId,
    string? VnpResponseCode,
    string? VnpTransactionNo,
    decimal Amount
);

// ==================== REVIEWS ====================
public record CreateReviewRequest(
    [Required] int TourId,
    int? BookingId,
    [Range(1, 5)] int Rating,
    [MaxLength(1000)] string? Comment
);

// ==================== REPORTS ====================
public record MonthlyStatDto(string Month, int BookingsCount, decimal Revenue);
public record TopTourStatDto(int TourId, string TourTitle, string DestinationName, int BookingsCount, int TotalGuests, decimal Revenue);

public record DashboardReportDto(
    decimal TotalRevenue,
    int TotalBookings,
    int ConfirmedBookings,
    int PendingBookings,
    int CancelledBookings,
    int PendingRefunds,
    int TotalCustomers,
    int ActiveTours,
    List<MonthlyStatDto> MonthlyStats,
    List<TopTourStatDto> TopTours
);

// ==================== CHATBOT ====================
public record ChatRequest(
    string? SessionId,
    [Required, MaxLength(500)] string Message,
    bool ResetContext = false
);

public record ChatbotTourCardDto(
    int TourId,
    string Title,
    string Slug,
    string DestinationName,
    int DurationDays,
    int DurationNights,
    string? ImageUrl,
    int? NextDepartureId,
    DateTime? NextDepartureDate,
    decimal Price,
    int AvailableSeats,
    decimal AverageRating
);

public record ChatbotEntitiesDto(
    string? Destination,
    decimal? MinBudget,
    decimal? MaxBudget,
    int? Month,
    int? DurationDays,
    int? Guests
);

public record ChatResponse(
    string SessionId,
    string Reply,
    string DetectedIntent,
    ChatbotEntitiesDto ExtractedEntities,
    List<ChatbotTourCardDto> RecommendedTours,
    List<string> QuickReplies
);
