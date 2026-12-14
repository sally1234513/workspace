using System.ComponentModel.DataAnnotations.Schema;

namespace Vending.Api.Data;

// =====================================================================================
//  Сущности EF Core (таблицы БД PostgreSQL). Имена столбцов приводятся к snake_case
//  автоматически (EFCore.NamingConventions).
// =====================================================================================

public class Country { public int CountryId { get; set; } public string Name { get; set; } = ""; public string IsoCode { get; set; } = ""; }
public class Manufacturer { public int ManufacturerId { get; set; } public string Name { get; set; } = ""; }
public class MachineType { public int MachineTypeId { get; set; } public string Name { get; set; } = ""; public bool SupportsCash { get; set; } public bool SupportsCard { get; set; } }
public class MachineStatus { public int StatusId { get; set; } public string Code { get; set; } = ""; public string Name { get; set; } = ""; public string Color { get; set; } = ""; }
public class ConnectionType { public int ConnectionTypeId { get; set; } public string Name { get; set; } = ""; }
public class Provider { public int ProviderId { get; set; } public string Name { get; set; } = ""; }

public class MachineModel
{
    public int ModelId { get; set; }
    public string Name { get; set; } = "";
    public int ManufacturerId { get; set; }
    public Manufacturer? Manufacturer { get; set; }
    public int CountryId { get; set; }
    public Country? Country { get; set; }
    public int MachineTypeId { get; set; }
    public MachineType? MachineType { get; set; }
    public string Category { get; set; } = "Снеки";
}

public class Modem
{
    public int ModemId { get; set; }
    public string Imei { get; set; } = "";
    public string Model { get; set; } = "";
    public int ProviderId { get; set; }
    public Provider? Provider { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime InstalledAt { get; set; }
}

public class Company
{
    public int CompanyId { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "franchisee";
    public string? Inn { get; set; }
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
}

public class UserRole { public int RoleId { get; set; } public string Code { get; set; } = ""; public string Name { get; set; } = ""; }

public class AppUser
{
    public int UserId { get; set; }
    public int CompanyId { get; set; }
    public Company? Company { get; set; }
    public int RoleId { get; set; }
    public UserRole? Role { get; set; }
    public string LastName { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string? MiddleName { get; set; }
    public string Email { get; set; } = "";
    public string? Phone { get; set; }
    public string? EmployeeNumber { get; set; }
    public string PasswordHash { get; set; } = "";
    public string? PhotoUrl { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public List<EngineerSkill> Skills { get; set; } = new();
}

public class EngineerSkill { public int UserId { get; set; } public int ModelId { get; set; } }

public class RefreshToken
{
    public long TokenId { get; set; }
    public int UserId { get; set; }
    public string Token { get; set; } = "";
    public DateTime IssuedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public AppUser? User { get; set; }
}

public class VendingMachine
{
    public int MachineId { get; set; }
    public string Name { get; set; } = "";
    public int CompanyId { get; set; }
    public int ModelId { get; set; }
    public int? ModemId { get; set; }
    public int StatusId { get; set; }
    public int ConnectionTypeId { get; set; }
    public string LocationAddress { get; set; } = "";
    public string? LocationPlace { get; set; }
    public string SerialNumber { get; set; } = "";
    public string InventoryNumber { get; set; } = "";
    public DateTime ManufactureDate { get; set; }
    public DateTime CommissionedDate { get; set; }
    public DateTime CreatedDate { get; set; }
    public DateTime? LastVerificationDate { get; set; }
    public int? VerificationIntervalMonths { get; set; }
    public DateTime? NextVerificationDate { get; set; }   // заполняется триггером БД
    public int? ResourceHours { get; set; }
    public int WorkedHours { get; set; }
    public DateTime? NextServiceDate { get; set; }
    public int ServiceDurationHours { get; set; }
    public DateTime? InventoryDate { get; set; }
    public int? LastVerifiedBy { get; set; }
    public decimal CashBalance { get; set; }
    public string? Notes { get; set; }
    public bool IsDeleted { get; set; }
}

public class EquipmentType { public int EquipmentTypeId { get; set; } public string Name { get; set; } = ""; }
public class MachineEquipment { public int MachineId { get; set; } public int EquipmentTypeId { get; set; } public string? SerialNumber { get; set; } public bool IsOk { get; set; } = true; public DateTime InstalledAt { get; set; } }

public class Product
{
    public int ProductId { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public string? Category { get; set; }
    public bool IsActive { get; set; } = true;
}

public class MachineInventory { public int MachineId { get; set; } public int ProductId { get; set; } public string? SlotCode { get; set; } public int Quantity { get; set; } public int MinQuantity { get; set; } }
public class PaymentMethod { public int PaymentMethodId { get; set; } public string Code { get; set; } = ""; public string Name { get; set; } = ""; }

public class Sale
{
    public long SaleId { get; set; }
    public int MachineId { get; set; }
    public int ProductId { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Amount { get; set; }
    public DateTime SaleAt { get; set; }
    public int PaymentMethodId { get; set; }
}

public class ServiceRecord
{
    public int ServiceId { get; set; }
    public int MachineId { get; set; }
    public DateTime ServiceDate { get; set; }
    public string WorkDescription { get; set; } = "";
    public string? Problems { get; set; }
    public int PerformerId { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class MachineEvent
{
    public long EventId { get; set; }
    public int MachineId { get; set; }
    public string Level { get; set; } = "info";
    public string Code { get; set; } = "";
    public string Message { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public bool IsResolved { get; set; }
}

public class MachineStatusHistory
{
    public long HistoryId { get; set; }
    public int MachineId { get; set; }
    public int? OldStatusId { get; set; }
    public int NewStatusId { get; set; }
    public DateTime ChangedAt { get; set; }
    public int? ChangedBy { get; set; }
    public string? Reason { get; set; }
}

public class CashCollection
{
    public int CollectionId { get; set; }
    public int MachineId { get; set; }
    public decimal Amount { get; set; }
    public DateTime CollectedAt { get; set; }
    public int? UserId { get; set; }
    public string? Note { get; set; }
}

public class MachineTelemetry
{
    public long TelemetryId { get; set; }
    public int MachineId { get; set; }
    public DateTime CapturedAt { get; set; }
    public bool IsOnline { get; set; }
    public int? SignalLevel { get; set; }
    public decimal CashAmount { get; set; }
    public string Loading { get; set; } = "{}";
    public string Statuses { get; set; } = "[]";
}

public class Notification
{
    public long NotificationId { get; set; }
    public int? MachineId { get; set; }
    public int? UserId { get; set; }
    public string Level { get; set; } = "info";
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public string Source { get; set; } = "server";
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class TmcCategory { public int CategoryId { get; set; } public string Name { get; set; } = ""; }
public class TmcItem { public int ItemId { get; set; } public int CategoryId { get; set; } public string Name { get; set; } = ""; public string Unit { get; set; } = ""; public decimal Quantity { get; set; } public decimal MinQuantity { get; set; } public decimal Price { get; set; } }
public class TmcMovement { public int MovementId { get; set; } public int ItemId { get; set; } public int? MachineId { get; set; } public string MovementType { get; set; } = ""; public decimal Quantity { get; set; } public DateTime MovedAt { get; set; } public int? UserId { get; set; } public string? Comment { get; set; } }

public class News { public int NewsId { get; set; } public string Title { get; set; } = ""; public string Body { get; set; } = ""; public DateTime PublishedAt { get; set; } public bool IsActive { get; set; } = true; public int? AuthorId { get; set; } }

public class WorkOrderType { public int TypeId { get; set; } public string Code { get; set; } = ""; public string Name { get; set; } = ""; }
public class WorkOrderStatus { public int StatusId { get; set; } public string Code { get; set; } = ""; public string Name { get; set; } = ""; }

public class WorkOrder
{
    public int WorkOrderId { get; set; }
    public string Number { get; set; } = "";
    public int MachineId { get; set; }
    public int TypeId { get; set; }
    public int StatusId { get; set; }
    public int Priority { get; set; } = 3;
    public DateTime ScheduledDate { get; set; }
    public int StartHour { get; set; } = 9;
    public decimal DurationHours { get; set; }
    public decimal TravelHours { get; set; } = 2;
    public int? EngineerId { get; set; }
    public string? Description { get; set; }
    public string? RejectReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
}

public class WorkOrderStatusHistory
{
    public long HistoryId { get; set; }
    public int WorkOrderId { get; set; }
    public int? OldStatusId { get; set; }
    public int NewStatusId { get; set; }
    public DateTime ChangedAt { get; set; }
    public int? ChangedBy { get; set; }
    public string? Comment { get; set; }
    public WorkOrder? WorkOrder { get; set; }
}

public class InspectionProtocol
{
    public int ProtocolId { get; set; }
    public int WorkOrderId { get; set; }
    public int MachineId { get; set; }
    public int EngineerId { get; set; }
    public string ProtocolType { get; set; } = "planned";
    public DateTime InspectedAt { get; set; }
    public string LocationName { get; set; } = "";
    public string ModelName { get; set; } = "";
    public string EngineerName { get; set; } = "";
    public string Checklist { get; set; } = "{}";
    public int? CounterValue { get; set; }
    public string Photos { get; set; } = "[]";
    public string? ClientSignature { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class Note
{
    public int NoteId { get; set; }
    public int UserId { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<NoteAttachment> Attachments { get; set; } = new();
}

public class NoteAttachment { public int AttachmentId { get; set; } public int NoteId { get; set; } public string Kind { get; set; } = "photo"; public string FileName { get; set; } = ""; public string Content { get; set; } = ""; public DateTime CreatedAt { get; set; } }

// ------------------------------- Представления (keyless) ---------------------------
public class MachineDetailView
{
    public int MachineId { get; set; }
    public string Name { get; set; } = "";
    public int CompanyId { get; set; }
    public string CompanyName { get; set; } = "";
    public int ModelId { get; set; }
    public string ModelName { get; set; } = "";
    public string ManufacturerName { get; set; } = "";
    public string CountryName { get; set; } = "";
    public string MachineTypeName { get; set; } = "";
    public bool SupportsCash { get; set; }
    public bool SupportsCard { get; set; }
    public int StatusId { get; set; }
    public string StatusCode { get; set; } = "";
    public string StatusName { get; set; } = "";
    public string StatusColor { get; set; } = "";
    public int? ModemId { get; set; }
    public string? ModemImei { get; set; }
    public string? ModemModel { get; set; }
    public string? ProviderName { get; set; }
    public int ConnectionTypeId { get; set; }
    public string ConnectionTypeName { get; set; } = "";
    public string LocationAddress { get; set; } = "";
    public string? LocationPlace { get; set; }
    public string SerialNumber { get; set; } = "";
    public string InventoryNumber { get; set; } = "";
    public DateTime ManufactureDate { get; set; }
    public DateTime CommissionedDate { get; set; }
    public DateTime CreatedDate { get; set; }
    public DateTime? LastVerificationDate { get; set; }
    public int? VerificationIntervalMonths { get; set; }
    public DateTime? NextVerificationDate { get; set; }
    public int? ResourceHours { get; set; }
    public int WorkedHours { get; set; }
    public decimal? ResourceUsedPercent { get; set; }
    public DateTime? NextServiceDate { get; set; }
    public int ServiceDurationHours { get; set; }
    public DateTime? InventoryDate { get; set; }
    public int? LastVerifiedBy { get; set; }
    public string? LastVerifiedByName { get; set; }
    public decimal CashBalance { get; set; }
    public string? Notes { get; set; }
    public decimal TotalRevenue { get; set; }
    public int SalesCount { get; set; }
    public DateTime? LastSaleAt { get; set; }
    public bool VerificationOverdue { get; set; }
}

public class ProductPropensityView
{
    public int ProductId { get; set; }
    public string Name { get; set; } = "";
    public string? Category { get; set; }
    public decimal Price { get; set; }
    public int SoldLast30Days { get; set; }
    public decimal RevenueLast30Days { get; set; }
    public decimal AvgDailySales { get; set; }
    public string SalesPropensity { get; set; } = "";
}

public class InventoryStatusView
{
    public int MachineId { get; set; }
    public string MachineName { get; set; } = "";
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public string? SlotCode { get; set; }
    public int Quantity { get; set; }
    public int MinQuantity { get; set; }
    public bool NeedsRestock { get; set; }
}
