using AegisCore.Services;
using Microsoft.AspNetCore.Authentication.Cookies;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddHttpClient();

builder.Services.AddSingleton<MLPipeline>();
builder.Services.AddSingleton<ComplianceCalculator>();

builder.Services.AddSingleton<SystemCollectorService>();
builder.Services.AddSingleton<LocalScanAdapter>();
builder.Services.AddSingleton<JsonDataStore>();
builder.Services.AddSingleton<AuditService>();
builder.Services.AddSingleton<ActivityLogService>();
builder.Services.AddSingleton<UserService>();
builder.Services.AddSingleton<AssetService>();
builder.Services.AddSingleton<BduMatchService>();
builder.Services.AddSingleton<ScannerService>();
builder.Services.AddSingleton<FstecImportService>();
builder.Services.AddSingleton<AssessmentService>();
builder.Services.AddSingleton<ReportService>();
builder.Services.AddSingleton<MlClientService>();
builder.Services.AddSingleton<SystemMonitoringSettings>();
builder.Services.AddSingleton<SystemMonitoringBackgroundService>();
builder.Services.AddSingleton<FullSystemAuditService>();
builder.Services.AddSingleton<WindowsNativeAuditService>();

builder.Services.AddHostedService(sp => sp.GetRequiredService<SystemMonitoringBackgroundService>());

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/login";
        options.AccessDeniedPath = "/login";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    });

builder.Services.AddAuthorization();

var app = builder.Build();

if (app.Environment.IsDevelopment()) app.UseDeveloperExceptionPage();
else app.UseExceptionHandler("/error");

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(name: "areas", pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}");
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();