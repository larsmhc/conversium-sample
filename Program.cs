using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Conversium.Services;
using System.IO;
using AspNetCoreRateLimit;
using Microsoft.AspNetCore.HttpOverrides;
using Azure.Data.Tables;
using Conversium.Utilities;

var builder = WebApplication.CreateBuilder(args);
var configuration = builder.Configuration;

//Commented out as HTTPS is being managed by Azure Web App
// Add the Kestrel configuration for HTTPS
//builder.WebHost.ConfigureKestrel(serverOptions =>
//{
//    string pfxFilePath = Path.Combine(builder.Environment.ContentRootPath, $"{configuration["KestralServer:SslPfxFilePath"]}", $"{configuration["KestralServer:SslPfxFile"]}");

//    if (builder.Environment.IsDevelopment())
//    {
//        serverOptions.ListenLocalhost(7106, listenOptions =>
//        {
//            listenOptions.UseHttps(pfxFilePath, $"{configuration["KestralServer:SslPfxPassword"]}");
//        });
//    }
//    else if (builder.Environment.IsProduction())
//    {
//        serverOptions.Listen(System.Net.IPAddress.Any, 443, listenOptions =>
//        {
//            listenOptions.UseHttps($"{configuration["KestralServer:SslPfxFilePath"]}", $"{configuration["KestralServer:SslPfxPassword"]}");
//        });
//    }
//});

//Explicitly call in environment variables: line of code here once overwrote them which was poor.
builder.Configuration.AddEnvironmentVariables();

// Add services and configure middleware for rate limiting
builder.Services.AddOptions();
builder.Services.AddMemoryCache();
builder.Services.Configure<IpRateLimitOptions>(builder.Configuration.GetSection("IpRateLimiting"));
builder.Services.Configure<IpRateLimitPolicies>(builder.Configuration.GetSection("IpRateLimitPolicies"));
builder.Services.AddInMemoryRateLimiting();
builder.Services.AddSingleton<IIpPolicyStore, MemoryCacheIpPolicyStore>();
builder.Services.AddSingleton<IRateLimitCounterStore, MemoryCacheRateLimitCounterStore>();
builder.Services.AddSingleton<IRateLimitConfiguration, RateLimitConfiguration>();


builder.Services.AddCors(options =>
{
    options.AddPolicy("CorsPolicy",
        builder => builder
            .WithOrigins("http://localhost:3000") // Replace with your front-end domain
            .AllowAnyMethod()
            .AllowAnyHeader()
            .AllowCredentials());
});

// Add services to the container.

builder.Services.AddControllers();
// Add named HttpClient for OpenAI
builder.Services.AddHttpClient("OpenAIEmbedding", c =>
{
    var configuration = builder.Configuration;
    c.BaseAddress = new Uri(configuration["OpenAI:ApiEmbeddingUrl"]);
    c.DefaultRequestHeaders.Add("Authorization", $"Bearer {configuration["OpenAI:ApiKey"]}");
});
builder.Services.AddHttpClient("OpenAICompletions", c =>
{
    var configuration = builder.Configuration;
    c.BaseAddress = new Uri(configuration["OpenAI:ApiUrlCompletions"]);
    c.DefaultRequestHeaders.Add("Authorization", $"Bearer {configuration["OpenAI:ApiKey"]}");
});
builder.Services.AddHttpClient("OpenAI", c =>
{
    var configuration = builder.Configuration;
    c.BaseAddress = new Uri(configuration["OpenAI:ApiUrl"]);
    c.DefaultRequestHeaders.Add("Authorization", $"Bearer {configuration["OpenAI:ApiKey"]}");
});
builder.Services.AddHttpClient("AzureOpenAI", c =>
{
    var configuration = builder.Configuration;
    c.BaseAddress = new Uri(configuration["AzureOpenAI:ApiUrl"]);
    c.DefaultRequestHeaders.Add("api-key", $"{configuration["AzureOpenAI:ApiKey"]}");
});
builder.Services.AddHttpClient("QdrantAPI", c =>
{
    var configuration = builder.Configuration;
    c.BaseAddress = new Uri(configuration["Qdrant:QdrantEndpoint"]);
    c.DefaultRequestHeaders.Add("api-key", $"{configuration["Qdrant:Apikey"]}");
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
});

// Register the second TableClient as a Singleton with a wrapper class
builder.Services.AddSingleton<UserMsgPromptsClient>(sp =>
    new UserMsgPromptsClient(new TableClient(configuration["UserMsgPrompts:AzureTableConnectionString"], "UserMsgPrompts")));

builder.Services.AddSingleton<ClientAccountsClient>(sp =>
    new ClientAccountsClient(new TableClient(configuration["ClientAccounts:AzureTableConnectionString"], "ClientAccounts")));

builder.Services.AddSingleton<InitializationService>();
builder.Services.AddScoped<EmailTriggerService>();
builder.Services.AddScoped<ApiService>();
builder.Services.AddScoped<ApiServiceCompletions>();
builder.Services.AddScoped<SanitizationService>();
builder.Services.AddSingleton<FileService>();
builder.Services.AddScoped<ErrorMessageService>();
builder.Services.AddScoped<OpenAIEmbeddingService>();
builder.Services.AddScoped<QdrantService>();
builder.Services.AddScoped<JsonMessageService>();
builder.Services.AddScoped<ChatPromptService>();
builder.Services.AddScoped<FirstResponseService>();
builder.Services.AddScoped<AzureTableStorageService>();
builder.Services.AddScoped<AzureTableStorageClientAccountsService>();
builder.Services.AddScoped<IntentExtractionService>();
builder.Services.AddScoped<AssetSearchService>();
builder.Services.AddScoped<ChatPromptWorkflowService>();

builder.Services.AddScoped<ILogger, Logger<Program>>();

// Jwt services
builder.Services.AddAuthentication(opt =>
{
    opt.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    opt.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true, 
        ClockSkew = TimeSpan.FromMinutes(15), // Allows a 15-minute clock skew
        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidAudience = builder.Configuration["Jwt:Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]))
    };
    options.Events = new JwtBearerEvents
    {
        OnAuthenticationFailed = context =>
        {
            // Access the logger from the services
            var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>();
            logger.LogError(context.Exception, "Authentication failed");

            return Task.CompletedTask;
        }
    };
});



// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Add Application Insights telemetry.
builder.Services.AddApplicationInsightsTelemetry(builder.Configuration["ApplicationInsights:InstrumentationKey"]);

var app = builder.Build();

// Configure Forwarded Headers Middleware to extract the real client IP from X-Forwarded-For header
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

// Initialize your resources like blob containers and tables before serving requests
var logger = app.Services.GetRequiredService<ILogger<Program>>();
await InitializeResourcesAsync(app.Services, logger);

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

//Commented out as HTTPS is being managed by Azure Web App
//app.UseHttpsRedirection();

app.UseCors("CorsPolicy");

// Use the rate limiting middleware
app.UseIpRateLimiting();

// Ensure the app uses authentication
app.UseAuthentication();

app.UseAuthorization();

app.MapControllers();

app.Run();

async Task InitializeResourcesAsync(IServiceProvider services, ILogger logger)
{
    try
    {
        // Access TableService from DI
        var initializationService = services.GetRequiredService<InitializationService>();

        await initializationService.CreateUserMsgPromptsTableIfNotExistsAsync();
        await initializationService.CreateClientAccountsTableIfNotExistsAsync();

        // Load file into cache on app start-up
        await initializationService.LoadFileIntoCacheAsync();
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error during resource initialization");
    }
}
