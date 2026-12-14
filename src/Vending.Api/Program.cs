using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Vending.Api.Data;
using Vending.Api.Endpoints;
using Vending.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// Утилита для генерации BCrypt-хеша пароля: dotnet run --project Vending.Api -- hash <пароль>
if (args.Length >= 2 && args[0] == "hash")
{
    Console.WriteLine(PasswordHasher.Hash(args[1]));
    return;
}

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Default"))
     .UseSnakeCaseNamingConvention());

builder.Services.AddScoped<JwtService>();
builder.Services.AddScoped<MonitorEmulator>();
builder.Services.AddScoped<MaintenanceService>();
builder.Services.AddScoped<MachineImportService>();
builder.Services.AddSingleton<PdfService>();

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

var jwtKey = builder.Configuration["Jwt:Key"]!;
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddCors(o => o.AddPolicy("all", p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Vending System API",
        Version = "v1",
        Description = "REST API информационной системы сети вендинговых аппаратов (модули: франчайзер desktop, web, мобильный инженер)"
    });
    o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Введите JWT-токен, полученный из POST /api/auth/login"
    });
    o.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        { new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }, Array.Empty<string>() }
    });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
    app.UseDeveloperExceptionPage();
else
    app.UseExceptionHandler(errorApp => errorApp.Run(async ctx =>
    {
        ctx.Response.StatusCode = 500;
        ctx.Response.ContentType = "application/json";
        await ctx.Response.WriteAsJsonAsync(new Vending.Shared.ApiError("Внутренняя ошибка сервера. Обратитесь к администратору."));
    }));

app.Use(async (ctx, next) =>
{
    var logger = ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("HttpDiagnostics");
    var timer = System.Diagnostics.Stopwatch.StartNew();
    var path = ctx.Request.Path.Value ?? "/";
    var traceId = ctx.TraceIdentifier;
    var failed = false;
    var disconnected = false;
    logger.LogInformation("Incoming request {Method} {Path} traceId={TraceId}", ctx.Request.Method, path, traceId);
    try
    {
        await next();
    }
    catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
    {
        disconnected = true;
        logger.LogWarning("Client disconnected while processing {Method} {Path} traceId={TraceId} elapsedMs={ElapsedMs}", ctx.Request.Method, path, traceId, timer.ElapsedMilliseconds);
        throw;
    }
    catch (Exception ex)
    {
        failed = true;
        logger.LogError(ex, "Request failed {Method} {Path} traceId={TraceId} elapsedMs={ElapsedMs}", ctx.Request.Method, path, traceId, timer.ElapsedMilliseconds);
        throw;
    }
    finally
    {
        var statusCode = failed ? StatusCodes.Status500InternalServerError
            : disconnected ? 499 : ctx.Response.StatusCode;
        var level = statusCode >= 500 ? LogLevel.Error
            : statusCode >= 400 ? LogLevel.Warning : LogLevel.Information;
        logger.Log(level, "Request completed {Method} {Path} status={StatusCode} traceId={TraceId} elapsedMs={ElapsedMs}",
            ctx.Request.Method, path, statusCode, traceId, timer.ElapsedMilliseconds);
    }
});

app.UseSwagger();
app.UseSwaggerUI(o => o.SwaggerEndpoint("/swagger/v1/swagger.json", "Vending System API v1"));
app.UseCors("all");
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok", time = DateTime.UtcNow })).WithTags("Система");
app.MapGet("/api/health/ready", async (AppDbContext db, ILoggerFactory loggerFactory, CancellationToken ct) =>
{
    var logger = loggerFactory.CreateLogger("DatabaseHealth");
    var timer = System.Diagnostics.Stopwatch.StartNew();
    try
    {
        var canConnect = await db.Database.CanConnectAsync(ct);
        if (!canConnect)
        {
            logger.LogWarning("Database readiness check failed: CanConnect returned false elapsedMs={ElapsedMs}", timer.ElapsedMilliseconds);
            return Results.Json(new { status = "unavailable", dependency = "database" }, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        logger.LogInformation("Database readiness check succeeded elapsedMs={ElapsedMs}", timer.ElapsedMilliseconds);
        return Results.Ok(new { status = "ready", dependency = "database", elapsedMs = timer.ElapsedMilliseconds });
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Database readiness check threw {ExceptionType} elapsedMs={ElapsedMs}", ex.GetType().Name, timer.ElapsedMilliseconds);
        return Results.Json(new { status = "unavailable", dependency = "database" }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}).WithTags("Система");

app.MapAuth();
app.MapMachines();
app.MapAdmin();
app.MapOperations();
app.MapAnalytics();
app.MapWorkOrders();

app.Run();
