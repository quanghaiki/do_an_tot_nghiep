using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using TourBooking.Api.Data;
using TourBooking.Api.DTOs;
using TourBooking.Api.Models;

namespace TourBooking.Api.Services;

public class AuthService
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;

    public AuthService(AppDbContext db, IConfiguration config)
    {
        _db = db;
        _config = config;
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest req)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        var exists = await _db.Users.AnyAsync(u => u.Email == email);
        if (exists)
            throw new ApiException(409, "Email này đã được đăng ký.");

        var user = new User
        {
            FullName = req.FullName.Trim(),
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password, workFactor: 10),
            Phone = req.Phone.Trim(),
            Address = req.Address?.Trim(),
            Role = "CUSTOMER",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        var token = GenerateJwt(user);
        return new AuthResponse(token, ToDto(user));
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest req)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email);

        if (user is null || !BCrypt.Net.BCrypt.Verify(req.Password, user.PasswordHash))
            throw new ApiException(401, "Email hoặc mật khẩu không chính xác.");

        if (!user.IsActive)
            throw new ApiException(403, "Tài khoản của bạn đã bị khóa. Vui lòng liên hệ quản trị viên.");

        var token = GenerateJwt(user);
        return new AuthResponse(token, ToDto(user));
    }

    public async Task<UserDto> GetProfileAsync(int userId)
    {
        var user = await _db.Users.FindAsync(userId)
            ?? throw new ApiException(404, "Không tìm thấy người dùng.");
        return ToDto(user);
    }

    public async Task<List<UserDto>> GetAllUsersAsync(string? keyword, string? role)
    {
        var query = _db.Users.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(role))
            query = query.Where(u => u.Role == role);

        var users = await query.OrderByDescending(u => u.CreatedAt).ToListAsync();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = TextHelper.NormalizeSearch(keyword);
            users = users.Where(u =>
                TextHelper.NormalizeSearch(u.FullName).Contains(kw) ||
                u.Email.ToLowerInvariant().Contains(kw) ||
                u.Phone.Contains(kw)).ToList();
        }

        return users.Select(ToDto).ToList();
    }

    public async Task<UserDto> UpdateUserRoleAsync(int userId, UpdateUserRoleRequest req)
    {
        var user = await _db.Users.FindAsync(userId)
            ?? throw new ApiException(404, "Không tìm thấy người dùng.");

        var normalizedRole = req.Role.Trim().ToUpperInvariant();
        if (normalizedRole != "CUSTOMER" && normalizedRole != "ADMIN")
            throw new ApiException(400, "Vai trò chỉ hỗ trợ CUSTOMER hoặc ADMIN.");

        user.Role = normalizedRole;
        user.IsActive = req.IsActive;
        await _db.SaveChangesAsync();

        return ToDto(user);
    }

    public string GenerateJwt(User user)
    {
        var secret = _config["Jwt:Key"] ?? "TourBooking_SuperSecret_JWT_Key_2026_ICTU_GraduationProject!";
        var issuer = _config["Jwt:Issuer"] ?? "TourBooking.Api";
        var audience = _config["Jwt:Audience"] ?? "TourBooking.Client";
        var expireMinutes = int.TryParse(_config["Jwt:ExpireMinutes"], out var mins) ? mins : 1440;

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Name, user.FullName),
            new Claim(ClaimTypes.Role, user.Role)
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(expireMinutes),
            signingCredentials: creds
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public static UserDto ToDto(User u) =>
        new(u.Id, u.FullName, u.Email, u.Phone, u.Address, u.Role, u.IsActive, u.CreatedAt);
}
