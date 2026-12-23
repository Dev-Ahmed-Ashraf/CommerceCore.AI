using CommerceCore.API.Hubs;
using CommerceCore.API.MCP;
using CommerceCore.API.Middleware;
using CommerceCore.API.Services;
using CommerceCore.Application;
using CommerceCore.Application.Interfaces;
using CommerceCore.Infrastructure.AI;
using CommerceCore.Infrastructure.Data;
using CommerceCore.Infrastructure.Data.Persistence;
using CommerceCore.Infrastructure.Data.Seed;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.AI;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// 1. Core Clean Architecture Module Registrations
builder.Services.AddApplication();
builder.Services.AddDataInfrastructure(builder.Configuration);
builder.Services.AddAiInfrastructure(builder.Configuration);

// 2. HTTP Context, Tenant Resolution & Token Services
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, HttpTenantContext>();
builder.Services.AddSingleton<JwtTokenService>();

// 3. Global Exception Handling & ProblemDetails
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

// 4. MCP Server & Tools that requires Tenant Resolution
builder.Services.AddScoped<McpTenantResolver>();

// 5. MCP Server & Tools that requires Tenant Resolution
builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly()
    .WithResourcesFromAssembly()
    .WithPromptsFromAssembly();

// 4. JWT Authentication & Role-Based Authorization
var jwtSection = builder.Configuration.GetSection("Jwt");
var secretKey = jwtSection["SecretKey"];
if (string.IsNullOrWhiteSpace(secretKey) || secretKey.Length < 32)
{
    throw new InvalidOperationException(
        "Jwt:SecretKey must be configured (>= 32 chars) via dotnet user-secrets or environment variables (Jwt__SecretKey).");
}



builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSection["Issuer"],
            ValidAudience = jwtSection["Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey))
        };

        // Allow SignalR WebSocket clients to pass access_token via query string
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs/copilot"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

// 5. Controllers, SignalR & CORS
builder.Services.AddControllers();
builder.Services.AddSignalR();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:4200"];

builder.Services.AddCors(options =>
{
    options.AddPolicy("AngularClient", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

// 6. Swagger / OpenAPI with JWT Bearer + X-Tenant-Id Support
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "CommerceCore.AI Sidecar Engine API",
        Version = "v1",
        Description = "Pluggable Multi-Tenant AI Sidecar Engine for B2B ERP/Distribution & E-Commerce (Foundational Skeleton)."
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter JWT token issued from POST /api/auth/dev-token"
    });

    options.AddSecurityDefinition("TenantHeader", new OpenApiSecurityScheme
    {
        Name = HttpTenantContext.TenantHeaderName,
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Header,
        Description = "Active Tenant GUID (e.g. 11111111-1111-1111-1111-111111111111 for Delta Trading)"
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        },
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "TenantHeader" }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "CommerceCore.AI API v1");
    });

    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CommerceDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DbInitializer");
    await CommerceDbSeeder.MigrateAndSeedAsync(db, logger);
}

app.UseCors("AngularClient");
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHub<CopilotHub>("/hubs/copilot");
app.MapMcp("/mcp").RequireAuthorization();
app.MapGet("/health", () => Results.Ok(new { status = "Healthy", service = "CommerceCore.AI.API", utc = DateTime.UtcNow }));

if (app.Environment.IsDevelopment())
{
    app.MapGet("/api/ai/ping", async (IChatClient chatClient, string? prompt) =>
    {
        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, "أنت مساعد عمليات لنظام تجارة إلكترونية. رد بشكل مفهوم ومختصر."),
            new(ChatRole.User, prompt ?? "إيه فايدة دمج الـ AI في أنظمة المخازن؟")
        };

        var options = new ChatOptions
        {
            Temperature = 0.8f,
            //MaxOutputTokens = 150
        };

        var response = await chatClient.GetResponseAsync(messages, options);

        return Results.Ok(new
        {
            Reply = response.Text,
            Model = response.ModelId,
            FinishReason = response.FinishReason?.Value,
            InputTokens = response.Usage?.InputTokenCount,
            OutputTokens = response.Usage?.OutputTokenCount
        });
    });
}
app.Run();