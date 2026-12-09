using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using iTutor.Common.Caching;
using iTutor.Common.Logging;
using Serilog;
using Serilog.Context;
using iTutor.TutorialService.Services;

var builder = WebApplication.CreateBuilder(args);

// ---- Logging (console + logs\tutorial-service-<date>.log, levels from appsettings "Serilog") ----
builder.AddNeetBeeLogging("tutorial-service");

// ---- Access tokens: issued by AuthenticationService, checked here with the same JWT settings ----
var issuer = builder.Configuration["Authentication:Jwt:Issuer"] ?? string.Empty;
var audience = builder.Configuration["Authentication:Jwt:Audience"] ?? string.Empty;
var signingKey = builder.Configuration["Authentication:Jwt:SigningKey"] ?? string.Empty;
if (signingKey.Length < 32)
    throw new InvalidOperationException(
        "Authentication:Jwt:SigningKey must be at least 32 characters. Set it with the environment variable Authentication__Jwt__SigningKey.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false; // keep raw "sub" / "unique_name" claim names
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "unique_name"
        };
    });
builder.Services.AddAuthorization();

// ---- Voice Q&A: questions and saved progress from SQL Server (dbo.Questions, "NeetBee" connection string) ----
builder.Services.AddScoped<IVoiceQuestionService, SqlVoiceQuestionService>();

// ---- Redis cache ("Redis" section) with the question bank loaded when the service starts ----
builder.Services.AddNeetBeeCache(builder.Configuration);
builder.Services.AddQuestionCatalog();

// ---- Azure AI Speech (optional; without a key the Voice Q&A page uses browser speech instead) ----
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<AzureSpeechService>(client => client.Timeout = TimeSpan.FromSeconds(15));

// ---- Web / API ----------------------------------------------------------------
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "NEET BEE Tutorial Service", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

// Correlation ID: reuse the ID the gateway forwarded (X-Correlation-Id), or create one.
app.Use(async (context, next) =>
{
    var correlationId = context.Request.Headers["X-Correlation-Id"].FirstOrDefault();
    if (string.IsNullOrWhiteSpace(correlationId) || correlationId.Length > 64)
        correlationId = Guid.NewGuid().ToString("N");

    context.Items["CorrelationId"] = correlationId;
    context.Response.Headers["X-Correlation-Id"] = correlationId;

    using (LogContext.PushProperty("CorrelationId", correlationId))
    {
        await next();
    }
});

app.UseSerilogRequestLogging();

// The API Gateway aggregates this JSON document for its Swagger UI.
app.UseSwagger();
if (app.Environment.IsDevelopment())
{
    app.UseSwaggerUI();
}

app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var error = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
    var logger = context.RequestServices.GetRequiredService<ILogger<Program>>();
    logger.LogError(error, "Unhandled error for {Method} {Path}: {Message}",
        context.Request.Method, context.Request.Path, error?.Message);

    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await context.Response.WriteAsJsonAsync(new Microsoft.AspNetCore.Mvc.ProblemDetails
    {
        Title = "Server error",
        Status = StatusCodes.Status500InternalServerError,
        Detail = app.Environment.IsDevelopment() ? error?.Message : "An unexpected error occurred."
    });
}));
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();
