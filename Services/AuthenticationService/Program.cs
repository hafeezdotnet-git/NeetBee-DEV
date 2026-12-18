using iTutor.AuthenticationService;
using iTutor.AuthenticationService.Controllers;
using iTutor.AuthenticationService.Configuration;
using iTutor.Common.Logging;
using iTutor.Common.Notifications;
using iTutor.AuthenticationService.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.OpenApi.Models;
using Serilog;
using Serilog.Context;

var builder = WebApplication.CreateBuilder(args);

// ---- Logging (console + logs\auth-service-<date>.log, levels from appsettings "Serilog") ----
builder.AddNeetBeeLogging("auth-service");

// ---- Sign-in logic and data access (shared with the web app's three-tier mode) ----
builder.Services.AddAuthenticationModule(builder.Configuration);
var jwt = builder.Configuration.GetSection($"{AuthOptions.SectionName}:Jwt").Get<JwtOptions>() ?? new JwtOptions();

// Sign-in code emails go through NotificationService over HTTP ("NotificationService" section).
builder.Services.AddNeetBeeNotificationClient(builder.Configuration);

// ---- Authentication (JWT bearer) ---------------------------------------------
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false; // keep raw "sub" / "unique_name" claim names
        options.TokenValidationParameters = AccessTokenRules.For(jwt);
    });

builder.Services.AddAuthorization();

// ---- Web / API ----------------------------------------------------------------
builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "NEET BEE Authentication Service", Version = "v1" });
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
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

// Correlation ID: reuse the ID the gateway forwarded (X-Correlation-Id), or create one. Every log line written
// while this request runs carries it, so the request can be followed across the web app, gateway and this service.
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

// One summary line per request: method, path, status code and elapsed time.
app.UseSerilogRequestLogging();

// The API Gateway aggregates this JSON document for its Swagger UI in Docker and other environments.
app.UseSwagger();
if (app.Environment.IsDevelopment())
{
    app.UseSwaggerUI();
}

// Log every unhandled exception with its details, so the cause appears in the service log file.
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
        // The exact message is returned only in Development. Other environments get a generic message.
        Detail = app.Environment.IsDevelopment() ? error?.Message : "An unexpected error occurred."
    });
}));
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();
