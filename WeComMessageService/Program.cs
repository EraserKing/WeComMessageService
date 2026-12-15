using DebtReminder.Database;
using DebtReminder.Models;
using DebtReminder.Models.Configurations;
using DebtReminder.Processors;
using DebtReminder.Services;
using Eastmoney.Services;
using HomeAssistant.Models.Configurations;
using HomeAssistant.Processors;
using HomeAssistant.Services;
using Microsoft.ApplicationInsights.Extensibility;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Mikan.Controllers;
using Mikan.Models.Configurations;
using Mikan.Processors;
using Mikan.Services;
using Qbittorrent.Models.Configurations;
using Qbittorrent.Processors;
using Qbittorrent.Services;
using Qinglong.Models.Configurations;
using Qinglong.Processors;
using Qinglong.Services;
using Synology.Models.Configurations;
using Synology.Processors;
using Synology.Services;
using TeamsPresence.Models.Configurations;
using TeamsPresence.Processors;
using TeamsPresence.Services;
using Todo.Controllers;
using Todo.Database;
using Todo.Filters;
using Todo.Models.Configurations;
using Todo.Processors;
using Todo.Services;
using Utilities.Utilities;
using WeComMessageService.Authentication;
using WeComCommon.Models.Configurations;
using WeComCommon.Processors.Interfaces;
using WeComCommon.Services;
using WeComMessageService.Telemetry;
using WeComMessageService.Utilities;

var builder = WebApplication.CreateBuilder(args);

var configSource = Environment.GetEnvironmentVariable("WCM_CONFIG_SOURCE") ?? "AZURE";
switch (configSource)
{
    case "AZURE":
        Console.WriteLine("Reading configuration from Azure");
        builder.Configuration.AddAzureAppConfiguration(options =>
        {
            options.Connect(Environment.GetEnvironmentVariable("WCM_CONFIG_SOURCE_AZURE"))
            .ConfigureRefresh(refreshOptions =>
                refreshOptions.Register("*", refreshAll: true)
                              .SetCacheExpiration(TimeSpan.FromDays(1)));
        });
        break;

    case "FILE":
        Console.WriteLine("Reading configuration from file");
        builder.Host.ConfigureAppConfiguration((hostingContext, appConfiguration) =>
        {
            appConfiguration.AddJsonFile(Environment.GetEnvironmentVariable("WCM_CONFIG_SOURCE_FILE"));
        });
        break;
}

if (builder.Environment.IsDevelopment())
{
    builder.WebHost.UseUrls("http://*:5170");
}

// Add services to the container.

var mvcBuilder = builder.Services.AddControllers(options => options.Filters.Add<TodoValidationExceptionFilter>());

// Controllers of the integration libraries are not discovered from the entry assembly, so every
// library that has one registers its assembly as an application part here.
mvcBuilder.AddApplicationPart(typeof(MikanController).Assembly);
mvcBuilder.AddApplicationPart(typeof(TodoController).Assembly);

builder.Services.AddApplicationInsightsTelemetry();
builder.Services.AddSingleton<ITelemetryInitializer, ApiKeyScrubbingInitializer>();

// Shared key authentication. The fallback policy makes it the default for every endpoint, so a
// controller or action is protected unless it is explicitly marked [AllowAnonymous].
builder.Services
    .AddAuthentication(ApiKeyAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyAuthenticationHandler.SchemeName, null);

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

builder.Services.AddCors(options =>
{
    options.AddPolicy(name: "default",
                      policy =>
                      {
                          policy.AllowAnyHeader().AllowAnyOrigin().AllowAnyMethod();
                      });
});

// Add memory cache for message deduplication
builder.Services.AddMemoryCache();

builder.Services.AddDbContextPool<DebtReminderContext>(options => options.UseCosmos(builder.Configuration.GetConnectionString("DebtReminderContext"), "DebtReminder"));
builder.Services.AddDbContextPool<TodoContext>(options => options.UseCosmos(builder.Configuration.GetConnectionString("TodoContext")!, "Todo"));

builder.Services.Configure<WeComServicesConfiguration>(builder.Configuration.GetSection("WeComServices"));
builder.Services.Configure<DebtServiceConfiguration>(builder.Configuration.GetSection("DebtService"));
builder.Services.Configure<QinglongServiceConfiguration>(builder.Configuration.GetSection("QinglongService"));
builder.Services.Configure<MikanServiceConfiguration>(builder.Configuration.GetSection("MikanService"));
builder.Services.Configure<QbittorrentServiceConfiguration>(builder.Configuration.GetSection("QbittorrentService"));
builder.Services.Configure<HomeAssistantConfiguration>(builder.Configuration.GetSection("HomeAssistant"));
builder.Services.Configure<SynologyConfiguration>(builder.Configuration.GetSection("Synology"));
builder.Services.Configure<TeamsPresenceConfiguration>(builder.Configuration.GetSection("TeamsPresence"));
builder.Services.Configure<TodoServiceConfiguration>(builder.Configuration.GetSection("TodoService"));
builder.Services.Configure<ApiConfiguration>(builder.Configuration.GetSection("Api"));

builder.Services.AddSingleton<WeComService>();
builder.Services.AddSingleton<ValueHolder<QbittorrentServiceConfigurationSite>>();

builder.Services.AddScoped<OnDemandAzureAppConfigurationRefresher>();

builder.Services.AddScoped<CosmosDbService<DebtReminderContext, DebtReminderModel>>();
builder.Services.AddScoped<DebtSubscriptionService>();
builder.Services.AddScoped<EastmoneyService>();
builder.Services.AddScoped<QinglongService>();
builder.Services.AddScoped<MikanService>();
builder.Services.AddScoped<QbittorrentService>();
builder.Services.AddScoped<HomeAssistantService>();
builder.Services.AddSingleton<SynologyService>();
builder.Services.AddScoped<TeamsPresenceService>();

builder.Services.AddScoped<TodoService>();

builder.Services.AddScoped<IProcessor, DebtMessageProcessor>();
builder.Services.AddScoped<DebtMessageProcessor>();

builder.Services.AddScoped<IProcessor, QinglongProcessor>();
builder.Services.AddScoped<QinglongProcessor>();

builder.Services.AddScoped<IProcessor, MikanProcessor>();
builder.Services.AddScoped<MikanProcessor>();

builder.Services.AddScoped<IProcessor, QbittorrentProcessor>();
builder.Services.AddScoped<QbittorrentProcessor>();

builder.Services.AddScoped<IProcessor, HomeAssistantProcessor>();
builder.Services.AddScoped<HomeAssistantProcessor>();

builder.Services.AddScoped<IProcessor, SynologyProcessor>();
builder.Services.AddScoped<SynologyProcessor>();

builder.Services.AddScoped<IProcessor, TeamsPresenceProcessor>();
builder.Services.AddScoped<TeamsPresenceProcessor>();

builder.Services.AddScoped<IProcessor, TodoProcessor>();
builder.Services.AddScoped<TodoProcessor>();

builder.Services.AddHostedService<NotificationService>();
builder.Services.AddSingleton<MikanBackgroundService>();
builder.Services.AddHostedService(provider => provider.GetService<MikanBackgroundService>());

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var debtReminderContext = scope.ServiceProvider.GetRequiredService<DebtReminderContext>();
    await debtReminderContext.Database.EnsureCreatedAsync();

    var todoContext = scope.ServiceProvider.GetRequiredService<TodoContext>();
    await todoContext.Database.EnsureCreatedAsync();
}

// Configure the HTTP request pipeline.
app.UseCors("default");

MountStatic(app, "todo", "/pages/todo");
MountStatic(app, "mikan", "/pages/mikan");

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();

static void MountStatic(WebApplication app, string folder, string requestPath)
{
    var root = Path.Combine(AppContext.BaseDirectory, "wwwroot", folder);
    if (!Directory.Exists(root))
    {
        app.Logger.LogWarning("STATIC: {Folder} was not copied to {Root}", folder, root);
        return;
    }

    var provider = new PhysicalFileProvider(root);
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = provider, RequestPath = requestPath });
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = provider,
        RequestPath = requestPath,
        // A redeploy must reach the browser on the next load; the etag still makes it a 304.
        OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "no-cache"
    });
}
