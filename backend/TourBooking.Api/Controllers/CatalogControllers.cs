using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TourBooking.Api.DTOs;
using TourBooking.Api.Services;

namespace TourBooking.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly AuthService _auth;

    public AuthController(AuthService auth) => _auth = auth;

    [HttpPost("register")]
    public async Task<ActionResult<AuthResponse>> Register([FromBody] RegisterRequest req)
        => Ok(await _auth.RegisterAsync(req));

    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest req)
        => Ok(await _auth.LoginAsync(req));

    [Authorize]
    [HttpGet("me")]
    public async Task<ActionResult<UserDto>> Me()
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        return Ok(await _auth.GetProfileAsync(userId));
    }

    [Authorize(Roles = "ADMIN")]
    [HttpGet("users")]
    public async Task<ActionResult<List<UserDto>>> GetUsers([FromQuery] string? keyword, [FromQuery] string? role)
        => Ok(await _auth.GetAllUsersAsync(keyword, role));

    [Authorize(Roles = "ADMIN")]
    [HttpPut("users/{id:int}")]
    public async Task<ActionResult<UserDto>> UpdateUser(int id, [FromBody] UpdateUserRoleRequest req)
        => Ok(await _auth.UpdateUserRoleAsync(id, req));
}

[ApiController]
[Route("api/destinations")]
public class DestinationsController : ControllerBase
{
    private readonly TourService _tours;

    public DestinationsController(TourService tours) => _tours = tours;

    [HttpGet]
    public async Task<ActionResult<List<DestinationDto>>> GetAll([FromQuery] bool includeInactive = false)
        => Ok(await _tours.GetDestinationsAsync(activeOnly: !includeInactive));

    [Authorize(Roles = "ADMIN")]
    [HttpPost]
    public async Task<ActionResult<DestinationDto>> Create([FromBody] DestinationUpsertRequest req)
        => Ok(await _tours.CreateDestinationAsync(req));

    [Authorize(Roles = "ADMIN")]
    [HttpPut("{id:int}")]
    public async Task<ActionResult<DestinationDto>> Update(int id, [FromBody] DestinationUpsertRequest req)
        => Ok(await _tours.UpdateDestinationAsync(id, req));

    [Authorize(Roles = "ADMIN")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await _tours.DeleteDestinationAsync(id);
        return NoContent();
    }
}

[ApiController]
[Route("api/tours")]
public class ToursController : ControllerBase
{
    private readonly TourService _tours;

    public ToursController(TourService tours) => _tours = tours;

    [HttpGet]
    public async Task<ActionResult<List<TourListItemDto>>> Search(
        [FromQuery] string? keyword,
        [FromQuery] int? destinationId,
        [FromQuery] string? region,
        [FromQuery] decimal? minPrice,
        [FromQuery] decimal? maxPrice,
        [FromQuery] int? month,
        [FromQuery] int? durationDays,
        [FromQuery] int? minSeats,
        [FromQuery] bool? featuredOnly,
        [FromQuery] string? sortBy,
        [FromQuery] bool includeInactive = false)
    {
        var allowInactive = includeInactive && User.IsInRole("ADMIN");
        return Ok(await _tours.SearchToursAsync(keyword, destinationId, region, minPrice, maxPrice, month, durationDays, minSeats, featuredOnly, sortBy, allowInactive));
    }

    [HttpGet("{idOrSlug}")]
    public async Task<ActionResult<TourDetailDto>> GetDetail(string idOrSlug)
        => Ok(await _tours.GetTourDetailAsync(idOrSlug));

    [Authorize(Roles = "ADMIN")]
    [HttpPost]
    public async Task<ActionResult<TourDetailDto>> Create([FromBody] TourUpsertRequest req)
        => Ok(await _tours.CreateTourAsync(req));

    [Authorize(Roles = "ADMIN")]
    [HttpPut("{id:int}")]
    public async Task<ActionResult<TourDetailDto>> Update(int id, [FromBody] TourUpsertRequest req)
        => Ok(await _tours.UpdateTourAsync(id, req));

    [Authorize(Roles = "ADMIN")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await _tours.DeleteTourAsync(id);
        return NoContent();
    }

    [Authorize(Roles = "ADMIN")]
    [HttpPost("{id:int}/images")]
    [RequestSizeLimit(6_000_000)]
    public async Task<ActionResult<TourImageDto>> UploadImage(int id, IFormFile file, [FromForm] string? caption, [FromForm] bool isPrimary = false)
        => Ok(await _tours.UploadTourImageAsync(id, file, caption, isPrimary));

    [Authorize(Roles = "ADMIN")]
    [HttpPost("{id:int}/itinerary-pdf")]
    [RequestSizeLimit(11_000_000)]
    public async Task<ActionResult<object>> UploadPdf(int id, IFormFile file)
    {
        var url = await _tours.UploadTourItineraryPdfAsync(id, file);
        return Ok(new { itineraryPdfUrl = url });
    }

    [Authorize]
    [HttpPost("{id:int}/reviews")]
    public async Task<ActionResult<ReviewDto>> CreateReview(int id, [FromBody] CreateReviewRequest req)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var fixedReq = req with { TourId = id };
        return Ok(await _tours.CreateReviewAsync(userId, fixedReq));
    }
}

[ApiController]
[Route("api/departures")]
public class DeparturesController : ControllerBase
{
    private readonly TourService _tours;

    public DeparturesController(TourService tours) => _tours = tours;

    [HttpGet]
    public async Task<ActionResult<List<DepartureDto>>> GetAll([FromQuery] int? tourId)
        => Ok(await _tours.GetDeparturesAsync(tourId));

    [Authorize(Roles = "ADMIN")]
    [HttpPost]
    public async Task<ActionResult<DepartureDto>> Create([FromBody] DepartureUpsertRequest req)
        => Ok(await _tours.CreateDepartureAsync(req));

    [Authorize(Roles = "ADMIN")]
    [HttpPut("{id:int}")]
    public async Task<ActionResult<DepartureDto>> Update(int id, [FromBody] DepartureUpsertRequest req)
        => Ok(await _tours.UpdateDepartureAsync(id, req));

    [Authorize(Roles = "ADMIN")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await _tours.DeleteDepartureAsync(id);
        return NoContent();
    }
}
