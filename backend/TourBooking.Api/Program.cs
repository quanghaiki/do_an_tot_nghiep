using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using TourBooking.Api.BackgroundServices;
using TourBooking.Api.Data;
using TourBooking.Api.Middleware;
using TourBooking.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// Hide Kestrel Server header (PI 4.1)
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

// Database configuration: MySQL (default per PI 3.1), optional SQLite fallback for zero-setup offline demos/tests
var dbProvider = builder.Configuration["Database:Provider"] ?? "MySQL";
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Server=localhost;Port=3306;Database=tour_booking_db;User=root;Password=;";

builder.Services.AddDbContext<AppDbContext>(options =>
{
    if (string.Equals(dbProvider, "Sqlite", StringComparison.OrdinalIgnoreCase))
    {
        var sqliteConn = builder.Configuration.GetConnectionString("SqliteConnection") ?? "Data Source=tour_booking_dev.db";
        options.UseSqlite(sqliteConn);
    }
    else
    {
        var mysqlVersionStr = builder.Configuration["Database:MySqlVersion"] ?? "8.0.36";
        var serverVersion = new MySqlServerVersion(Version.Parse(mysqlVersionStr));
        options.UseMySql(connectionString, serverVersion, mySqlOptions =>
        {
            mySqlOptions.EnableRetryOnFailure(3);
        });
    }
});

// JWT Authentication & Role Authorization (PI 3.4)
var jwtKey = builder.Configuration["Jwt:Key"] ?? "TourBooking_SuperSecret_JWT_Key_2026_ICTU_GraduationProject!";
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "TourBooking.Api";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "TourBooking.Client";

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };
    });

builder.Services.AddAuthorization();

// CORS for Vercel Frontend & local Vite dev server
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:5173", "http://localhost:3000"];

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendCors", policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

// Register SOA Services
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<TourService>();
builder.Services.AddScoped<BookingService>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<ChatbotService>();
builder.Services.AddScoped<DbSeeder>();
builder.Services.AddHostedService<BookingMaintenanceWorker>();

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "VietTravel Tour Booking & Chatbot Web API",
        Version = "v1",
        Description = "Hệ thống Web API đặt tour du lịch tích hợp Chatbot tư vấn theo kiến trúc SOA."
    });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "Nhập JWT theo định dạng: Bearer {token}",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

// Ensure uploads directory exists
var uploadsPath = Path.Combine(app.Environment.ContentRootPath, "uploads");
Directory.CreateDirectory(Path.Combine(uploadsPath, "images"));
Directory.CreateDirectory(Path.Combine(uploadsPath, "itineraries"));

// Auto-create database & seed 50 users + 50 test files (PI 4.2)
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.EnsureCreatedAsync();

    var seeder = scope.ServiceProvider.GetRequiredService<DbSeeder>();
    await seeder.SeedAsync();
}

app.UseMiddleware<ExceptionAndSecurityMiddleware>();

if (app.Environment.IsDevelopment() || builder.Configuration.GetValue<bool>("Swagger:Enabled", true))
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("FrontendCors");

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(uploadsPath),
    RequestPath = "/uploads"
});

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", () => Results.Ok(new
{
    status = "healthy",
    service = "TourBooking.Api",
    databaseProvider = dbProvider,
    timestamp = DateTime.UtcNow
}));

app.MapControllers();

app.Run();
