using NetworkMonitor.Hubs;
using NetworkMonitor.Services;

var builder = WebApplication.CreateBuilder(args);

// ── Services ───────────────────────────────────────────────────────────────
builder.Services.AddRazorPages();
builder.Services.AddServerSideBlazor();

// SignalR — real-time communication between backend and browser
builder.Services.AddSignalR(options =>
{
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();
    options.MaximumReceiveMessageSize = 1024 * 1024; // 1 MB
});

// Application services (singleton to share state across the app)
builder.Services.AddSingleton<NetworkDataService>();

// Background services
builder.Services.AddHostedService<TcpServerService>();
builder.Services.AddHostedService<DeviceSimulatorService>();

// Logging
builder.Logging.SetMinimumLevel(
    builder.Environment.IsDevelopment() ? LogLevel.Information : LogLevel.Warning);

var app = builder.Build();

// ── Middleware ─────────────────────────────────────────────────────────────
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseStaticFiles();
app.UseRouting();

// ── Endpoints ──────────────────────────────────────────────────────────────
app.MapHub<NetworkHub>("/hubs/network");
app.MapBlazorHub();
app.MapFallbackToPage("/_Host");

// Log startup info
var logger = app.Services.GetRequiredService<ILogger<Program>>();
var tcpPort = app.Configuration.GetValue<int>("TcpServer:Port", 9001);
logger.LogInformation("NetworkMonitor starting — Web UI on http://localhost:5000, TCP server on port {Port}", tcpPort);

app.Run();
