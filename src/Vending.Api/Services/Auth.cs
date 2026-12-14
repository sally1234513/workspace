using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Vending.Api.Data;
using Vending.Shared;

namespace Vending.Api.Services;

public static class PasswordHasher
{
    public static string Hash(string password) => BCrypt.Net.BCrypt.HashPassword(password, workFactor: 10);
    public static bool Verify(string password, string hash) => BCrypt.Net.BCrypt.Verify(password, hash);
}

public class JwtService(IConfiguration cfg)
{
    public (string Token, int ExpiresIn) CreateAccessToken(AppUser user)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(cfg["Jwt:Key"]!));
        var minutes = int.Parse(cfg["Jwt:AccessTokenMinutes"] ?? "60");
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.UserId.ToString()),
            new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Role, user.Role?.Code ?? "user"),
            new("fullName", $"{user.LastName} {user.FirstName}")
        };
        var token = new JwtSecurityToken(
            issuer: cfg["Jwt:Issuer"],
            audience: cfg["Jwt:Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(minutes),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return (new JwtSecurityTokenHandler().WriteToken(token), minutes * 60);
    }

    public async Task<string> CreateRefreshTokenAsync(AppDbContext db, int userId)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = userId,
            Token = token,
            IssuedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(int.Parse(cfg["Jwt:RefreshTokenDays"] ?? "14"))
        });
        await db.SaveChangesAsync();
        return token;
    }
}

// ------------------------------- Преобразование сущностей в DTO --------------------
public static class Map
{
    public static MachineDto Machine(MachineDetailView v) => new(
        v.MachineId, v.Name, v.CompanyId, v.CompanyName, v.ModelId, v.ModelName, v.ManufacturerName, v.CountryName,
        v.MachineTypeName, v.SupportsCash, v.SupportsCard, v.StatusId, v.StatusCode, v.StatusName, v.StatusColor,
        v.ModemId, v.ModemImei, v.ModemModel, v.ProviderName, v.ConnectionTypeId, v.ConnectionTypeName,
        v.LocationAddress, v.LocationPlace, v.SerialNumber, v.InventoryNumber, v.ManufactureDate, v.CommissionedDate,
        v.CreatedDate, v.LastVerificationDate, v.VerificationIntervalMonths, v.NextVerificationDate, v.ResourceHours,
        v.WorkedHours, v.ResourceUsedPercent, v.NextServiceDate, v.ServiceDurationHours, v.InventoryDate,
        v.LastVerifiedBy, v.LastVerifiedByName, v.CashBalance, v.TotalRevenue, v.SalesCount, v.LastSaleAt, v.Notes,
        v.VerificationOverdue);

    public static UserDto User(AppUser u) => new(
        u.UserId, u.CompanyId, u.Company?.Name ?? "", u.RoleId, u.Role?.Code ?? "", u.Role?.Name ?? "",
        u.LastName, u.FirstName, u.MiddleName, u.Email, u.Phone, u.EmployeeNumber, u.PhotoUrl, u.IsActive,
        u.Skills.Select(s => s.ModelId).ToArray());

    public static CompanyDto Company(Company c, int machineCount) =>
        new(c.CompanyId, c.Name, c.Kind, c.Inn, c.Address, c.Phone, c.Email, c.IsActive, machineCount);

    public static ModemDto Modem(Modem m, int? machineId, string? machineName) =>
        new(m.ModemId, m.Imei, m.Model, m.ProviderId, m.Provider?.Name ?? "", m.IsActive, m.InstalledAt, machineId, machineName);

    public static EventDto Event(MachineEvent e, string machineName) =>
        new(e.EventId, e.MachineId, machineName, e.Level, e.Code, e.Message, e.CreatedAt, e.IsResolved);

    public static ServiceRecordDto Service(ServiceRecord s, string machineName, string performerName) =>
        new(s.ServiceId, s.MachineId, machineName, s.ServiceDate, s.WorkDescription, s.Problems, s.PerformerId, performerName);

    public static InventoryDto Inventory(InventoryStatusView v) =>
        new(v.MachineId, v.MachineName, v.ProductId, v.ProductName, v.SlotCode, v.Quantity, v.MinQuantity, v.NeedsRestock);

    public static NotificationDto Notification(Notification n, string? machineName) =>
        new(n.NotificationId, n.MachineId, machineName, n.Level, n.Title, n.Message, n.Source, n.IsRead, n.CreatedAt);

    public static WorkOrderDto WorkOrder(WorkOrder o, MachineDetailView m, string typeCode, string typeName, string statusCode, string statusName, string? engineerName) => new(
        o.WorkOrderId, o.Number, o.MachineId, m.Name, m.ModelName, m.LocationAddress, m.CompanyName, m.ModelId,
        o.TypeId, typeCode, typeName, o.StatusId, statusCode, statusName, o.Priority, o.ScheduledDate, o.StartHour,
        o.DurationHours, o.TravelHours, o.EngineerId, engineerName, o.Description, o.RejectReason, o.CreatedAt, o.ClosedAt);

    public static MaintenanceMachineDto MaintenanceMachine(MachineDetailView v) => new(
        v.MachineId, v.Name, v.ModelName, v.LocationAddress, v.CompanyName, v.ResourceHours, v.WorkedHours,
        v.ResourceUsedPercent, v.LastVerificationDate, v.VerificationIntervalMonths, v.NextVerificationDate, v.NextServiceDate);

    public static string FormatDate(DateTime? d) => d?.ToString("dd.MM.yyyy") ?? "—";
}

public static class HttpContextExtensions
{
    public static int? UserId(this HttpContext ctx)
    {
        var s = ctx.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? ctx.User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        return int.TryParse(s, out var id) ? id : null;
    }

    public static DateTime ToUtc(this DateTime dt) => dt.Kind switch
    {
        DateTimeKind.Utc => dt,
        DateTimeKind.Local => dt.ToUniversalTime(),
        _ => DateTime.SpecifyKind(dt, DateTimeKind.Utc)
    };
}
