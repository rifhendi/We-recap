using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SiteAttendance.Data;
using SiteAttendance.Models;
using SiteAttendance.Services;

var builder = WebApplication.CreateBuilder(args);

// Cloud Port Binding (Render/Railway/Heroku $PORT support)
var envPort = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrEmpty(envPort))
{
    builder.WebHost.UseUrls($"http://+:{envPort}");
}

// Load local overrides if present (e.g. Supabase credentials for local testing, ignored in git)
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

// 1. Resolve PostgreSQL Connection String (Support DATABASE_URL standard)
string? databaseUrl = Environment.GetEnvironmentVariable("DATABASE_URL");
string connectionString = !string.IsNullOrWhiteSpace(databaseUrl)
    ? ConvertDatabaseUrlToNpgsql(databaseUrl)
    : builder.Configuration.GetConnectionString("DefaultConnection") 
      ?? "Data Source=site_attendance.db";

// 2. Setup Entity Framework Core (PostgreSQL Default / Auto-Fallback to SQLite)
bool useInMemory = builder.Configuration.GetValue<bool>("UseInMemoryDatabase") 
                   || Environment.GetEnvironmentVariable("USE_IN_MEMORY_DB") == "true"
                   || connectionString.Equals("InMemory", StringComparison.OrdinalIgnoreCase);

bool useSqlite = builder.Configuration.GetValue<bool>("UseSqlite")
                 || Environment.GetEnvironmentVariable("USE_SQLITE") == "true"
                 || connectionString.StartsWith("Data Source=", StringComparison.OrdinalIgnoreCase)
                 || connectionString.EndsWith(".db", StringComparison.OrdinalIgnoreCase);

// Cek ketersediaan PostgreSQL jika koneksi mengarah ke PostgreSQL (Supabase / Remote)
bool isPostgresAvailable = false;
if (!useInMemory && !useSqlite && !string.IsNullOrWhiteSpace(connectionString))
{
    try
    {
        var testBuilder = new NpgsqlConnectionStringBuilder(connectionString)
        {
            Timeout = 3,
            CommandTimeout = 3
        };
        using var testConn = new NpgsqlConnection(testBuilder.ToString());
        testConn.Open();
        isPostgresAvailable = true;
        Console.WriteLine("[DB Info] Koneksi ke database Cloud PostgreSQL (Supabase) berhasil aktif.");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[DB Notice] PostgreSQL Cloud tidak dapat tersambung ({ex.Message}). Beralih otomatis ke database lokal SQLite agar login dan aplikasi tetap 100% berjalan normal.");
    }
}

string sqliteDbPath = Path.Combine(AppContext.BaseDirectory, "site_attendance.db");

builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    if (useInMemory)
    {
        options.UseInMemoryDatabase("SiteAttendanceDemoDb");
    }
    else if (isPostgresAvailable)
    {
        options.UseNpgsql(connectionString, npgsqlOptions =>
        {
            npgsqlOptions.EnableRetryOnFailure(
                maxRetryCount: 3,
                maxRetryDelay: TimeSpan.FromSeconds(5),
                errorCodesToAdd: null);
        });
    }
    else
    {
        options.UseSqlite($"Data Source={sqliteDbPath}");
    }
});

// 3. Setup ASP.NET Core Identity untuk Autentikasi Administrator
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequiredLength = 8;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.SignIn.RequireConfirmedAccount = false;
    options.User.RequireUniqueEmail = false;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

// 4. Setup Cookie Authentication & Security
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "SiteAttendance.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.ExpireTimeSpan = TimeSpan.FromHours(10);
    options.SlidingExpiration = true;
});

// 5. Setup Razor Pages & Global Authorization
builder.Services.AddRazorPages(options =>
{
    // Seluruh halaman pengelolaan wajib login administrator
    options.Conventions.AuthorizeFolder("/");
    options.Conventions.AllowAnonymousToFolder("/Account");
});

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

// 6. Register Application Services (Modular Monolith)
builder.Services.AddScoped<IAuditLogService, AuditLogService>();
builder.Services.AddScoped<IEmployeeService, EmployeeService>();
builder.Services.AddScoped<IAttendanceService, AttendanceService>();
builder.Services.AddScoped<IAnalyticsService, AnalyticsService>();
builder.Services.AddScoped<IExportService, ExportService>();
builder.Services.AddScoped<IDatabaseBackupService, DatabaseBackupService>();

var app = builder.Build();

// 7. Auto-migration & Database Seeding pada Startup
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var logger = services.GetRequiredService<ILogger<Program>>();
    try
    {
        var context = services.GetRequiredService<ApplicationDbContext>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();

        logger.LogInformation("Memulai inisialisasi database PostgreSQL...");
        await DbInitializer.InitializeAsync(context, userManager, roleManager, logger);
        logger.LogInformation("Inisialisasi database PostgreSQL berhasil.");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Perhatian: Inisialisasi PostgreSQL belum dapat tersambung. Pastikan PostgreSQL Cloud/Local aktif dengan connection string yang benar.");
    }
}

// 8. HTTP Pipeline Configuration
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapRazorPages();

app.Run();

// Helper untuk konversi DATABASE_URL ke Npgsql format (Heroku/Render/Railway/Supabase/Neon)
static string ConvertDatabaseUrlToNpgsql(string databaseUrl)
{
    if (string.IsNullOrWhiteSpace(databaseUrl)) return databaseUrl;

    if (!databaseUrl.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) && 
        !databaseUrl.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
    {
        return databaseUrl;
    }

    try
    {
        // Handle postgresql://user:pass@host:port/dbname with regex to support passwords containing '@'
        var match = System.Text.RegularExpressions.Regex.Match(
            databaseUrl, 
            @"^postgres(?:ql)?://(?<user>[^:]+):(?<pass>.+)@(?<host>[^:/]+)(?::(?<port>\d+))?/(?<db>[^?]+)");

        if (match.Success)
        {
            var user = Uri.UnescapeDataString(match.Groups["user"].Value);
            var pass = Uri.UnescapeDataString(match.Groups["pass"].Value);
            var host = match.Groups["host"].Value;
            var port = match.Groups["port"].Success ? int.Parse(match.Groups["port"].Value) : 5432;
            var db = match.Groups["db"].Value;

            var builder = new NpgsqlConnectionStringBuilder
            {
                Host = host,
                Port = port,
                Database = db,
                Username = user,
                Password = pass,
                SslMode = SslMode.Require
            };
            return builder.ToString();
        }
    }
    catch
    {
        // Fallback to Uri standard parsing
        try
        {
            var uri = new Uri(databaseUrl);
            var userInfo = uri.UserInfo.Split(':');
            var builder = new NpgsqlConnectionStringBuilder
            {
                Host = uri.Host,
                Port = uri.Port > 0 ? uri.Port : 5432,
                Database = uri.AbsolutePath.TrimStart('/'),
                Username = userInfo.Length > 0 ? Uri.UnescapeDataString(userInfo[0]) : "",
                Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : "",
                SslMode = SslMode.Require
            };
            return builder.ToString();
        }
        catch
        {
            // return as-is
        }
    }

    return databaseUrl;
}
