namespace Vending.Shared;

// =====================================================================================
//  Общие контракты (DTO) для всех модулей системы: API, desktop, web, mobile
// =====================================================================================

// ------------------------------- Авторизация ---------------------------------------
public record LoginRequest(string Email, string Password);
public record RefreshRequest(string RefreshToken);
public record LoginResponse(string AccessToken, string RefreshToken, int ExpiresIn, UserDto User);

public record UserDto(
    int UserId,
    int CompanyId,
    string CompanyName,
    int RoleId,
    string RoleCode,
    string RoleName,
    string LastName,
    string FirstName,
    string? MiddleName,
    string Email,
    string? Phone,
    string? EmployeeNumber,
    string? PhotoUrl,
    bool IsActive,
    int[]? ModelIds = null)
{
    public string FullName => $"{LastName} {FirstName}{(MiddleName is null ? "" : " " + MiddleName)}";
    public string ShortName => $"{LastName} {FirstName.FirstOrDefault()}.{(MiddleName is null ? "" : MiddleName.FirstOrDefault() + ".")}";
}

public record UserEditDto(
    int? UserId,
    int CompanyId,
    int RoleId,
    string LastName,
    string FirstName,
    string? MiddleName,
    string Email,
    string? Phone,
    string? EmployeeNumber,
    string? Password,
    bool IsActive,
    int[]? ModelIds);

// ------------------------------- Торговые автоматы --------------------------------
public record MachineDto(
    int MachineId,
    string Name,
    int CompanyId,
    string CompanyName,
    int ModelId,
    string ModelName,
    string ManufacturerName,
    string CountryName,
    string MachineTypeName,
    bool SupportsCash,
    bool SupportsCard,
    int StatusId,
    string StatusCode,
    string StatusName,
    string StatusColor,
    int? ModemId,
    string? ModemImei,
    string? ModemModel,
    string? ProviderName,
    int ConnectionTypeId,
    string ConnectionTypeName,
    string LocationAddress,
    string? LocationPlace,
    string SerialNumber,
    string InventoryNumber,
    DateTime ManufactureDate,
    DateTime CommissionedDate,
    DateTime CreatedDate,
    DateTime? LastVerificationDate,
    int? VerificationIntervalMonths,
    DateTime? NextVerificationDate,
    int? ResourceHours,
    int WorkedHours,
    decimal? ResourceUsedPercent,
    DateTime? NextServiceDate,
    int ServiceDurationHours,
    DateTime? InventoryDate,
    int? LastVerifiedBy,
    string? LastVerifiedByName,
    decimal CashBalance,
    decimal TotalRevenue,
    int SalesCount,
    DateTime? LastSaleAt,
    string? Notes,
    bool VerificationOverdue);

public record MachineEditDto(
    int? MachineId,
    string Name,
    int CompanyId,
    int ModelId,
    int? ModemId,
    int StatusId,
    int ConnectionTypeId,
    string LocationAddress,
    string? LocationPlace,
    string SerialNumber,
    string InventoryNumber,
    DateTime ManufactureDate,
    DateTime CommissionedDate,
    DateTime? LastVerificationDate,
    int? VerificationIntervalMonths,
    int? ResourceHours,
    int WorkedHours,
    DateTime? NextServiceDate,
    int ServiceDurationHours,
    DateTime? InventoryDate,
    int? LastVerifiedBy,
    decimal CashBalance,
    string? Notes);

public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public record LookupItem(int Id, string Name, string? Extra = null);

public record DictionariesDto(
    IReadOnlyList<LookupItem> Companies,
    IReadOnlyList<LookupItem> Models,
    IReadOnlyList<LookupItem> Statuses,
    IReadOnlyList<LookupItem> MachineTypes,
    IReadOnlyList<LookupItem> ConnectionTypes,
    IReadOnlyList<LookupItem> Countries,
    IReadOnlyList<LookupItem> Manufacturers,
    IReadOnlyList<LookupItem> Modems,
    IReadOnlyList<LookupItem> Engineers,
    IReadOnlyList<LookupItem> Roles,
    IReadOnlyList<LookupItem> PaymentMethods);

public record MachineDetailsDto(
    MachineDto Machine,
    IReadOnlyList<InventoryDto> Inventory,
    IReadOnlyList<EquipmentDto> Equipment,
    IReadOnlyList<EventDto> Events,
    IReadOnlyList<StatusHistoryDto> StatusHistory,
    IReadOnlyList<ServiceRecordDto> ServiceRecords);

// ------------------------------- Компании / пользователи / модемы ------------------
public record CompanyDto(int CompanyId, string Name, string Kind, string? Inn, string? Address, string? Phone, string? Email, bool IsActive, int MachineCount);
public record CompanyEditDto(int? CompanyId, string Name, string Kind, string? Inn, string? Address, string? Phone, string? Email, bool IsActive);
public record ModemDto(int ModemId, string Imei, string Model, int ProviderId, string ProviderName, bool IsActive, DateTime InstalledAt, int? MachineId, string? MachineName);
public record ModemEditDto(int? ModemId, string Imei, string Model, int ProviderId, bool IsActive, DateTime InstalledAt);

// ------------------------------- Товары / запасы / продажи ------------------------
public record ProductDto(int ProductId, string Name, string? Description, decimal Price, string? Category, bool IsActive, int SoldLast30Days, decimal RevenueLast30Days, decimal AvgDailySales, string SalesPropensity);
public record ProductEditDto(int? ProductId, string Name, string? Description, decimal Price, string? Category, bool IsActive);
public record InventoryDto(int MachineId, string MachineName, int ProductId, string ProductName, string? SlotCode, int Quantity, int MinQuantity, bool NeedsRestock);
public record InventoryEditDto(int MachineId, int ProductId, string? SlotCode, int Quantity, int MinQuantity);
public record SaleDto(long SaleId, int MachineId, string MachineName, int ProductId, string ProductName, int Quantity, decimal UnitPrice, decimal Amount, DateTime SaleAt, string PaymentMethod);
public record SaleCreateDto(int MachineId, int ProductId, int Quantity, int PaymentMethodId, DateTime? SaleAt);

// ------------------------------- Обслуживание / события ----------------------------
public record ServiceRecordDto(int ServiceId, int MachineId, string MachineName, DateTime ServiceDate, string WorkDescription, string? Problems, int PerformerId, string PerformerName);
public record ServiceRecordCreateDto(int MachineId, DateTime ServiceDate, string WorkDescription, string? Problems, int PerformerId);
public record EventDto(long EventId, int MachineId, string MachineName, string Level, string Code, string Message, DateTime CreatedAt, bool IsResolved);
public record StatusHistoryDto(long HistoryId, int MachineId, string? OldStatusName, string NewStatusName, DateTime ChangedAt, string? ChangedByName, string? Reason);

// ------------------------------- Главная ------------------------------------------
public record SalesPointDto(DateTime Date, decimal Amount, int Count);
public record NewsDto(int NewsId, string Title, string Body, DateTime PublishedAt);
public record NewsEditDto(int? NewsId, string Title, string Body);

public record DashboardDto(
    int TotalMachines,
    int WorkingCount,
    int BrokenCount,
    int ServiceCount,
    decimal EfficiencyPercent,
    decimal SalesToday,
    int SalesCountToday,
    decimal SalesWeek,
    decimal SalesMonth,
    decimal CollectedToday,
    decimal CollectedWeek,
    decimal CashInMachines,
    int ServicesWeek,
    int OrdersNew,
    IReadOnlyList<SalesPointDto> SalesDynamics,
    IReadOnlyList<NewsDto> News);

// ------------------------------- Монитор ТА ---------------------------------------
public record TelemetryDto(bool IsOnline, int? SignalLevel, decimal CashAmount, Dictionary<string, int> Loading, IReadOnlyList<string> Statuses, DateTime CapturedAt);
public record MonitorMachineDto(
    int MachineId,
    string Name,
    string Place,
    string ModelName,
    string CompanyName,
    string StatusCode,
    string StatusName,
    string StatusColor,
    int ConnectionTypeId,
    string ConnectionTypeName,
    string? ProviderName,
    decimal CashBalance,
    TelemetryDto Telemetry,
    IReadOnlyList<EventDto> Events,
    IReadOnlyList<EquipmentDto> Equipment,
    string? Notes);

public record EquipmentDto(int EquipmentTypeId, string Name, string? SerialNumber, bool IsOk);
public record MonitorResponse(IReadOnlyList<MonitorMachineDto> Items, int TotalMachines, decimal TotalCash, IReadOnlyList<LookupItem> ExtraStatuses);

// ------------------------------- Уведомления --------------------------------------
public record NotificationDto(long NotificationId, int? MachineId, string? MachineName, string Level, string Title, string Message, string Source, bool IsRead, DateTime CreatedAt);
public record NotificationCreateDto(int? MachineId, string Level, string Title, string Message);

// ------------------------------- ТМЦ ----------------------------------------------
public record TmcItemDto(int ItemId, int CategoryId, string CategoryName, string Name, string Unit, decimal Quantity, decimal MinQuantity, decimal Price, bool NeedsRestock);
public record TmcItemEditDto(int? ItemId, int CategoryId, string Name, string Unit, decimal MinQuantity, decimal Price);
public record TmcMovementDto(int MovementId, int ItemId, string ItemName, int? MachineId, string? MachineName, string MovementType, decimal Quantity, DateTime MovedAt, string? UserName, string? Comment);
public record TmcMovementCreateDto(int ItemId, int? MachineId, string MovementType, decimal Quantity, string? Comment);

// ------------------------------- Отчёты -------------------------------------------
public record MachineSalesReportDto(int MachineId, string Name, string CompanyName, decimal Amount, int Count, decimal Share);
public record ProductReportDto(int ProductId, string Name, string Category, decimal Amount, int Quantity, decimal AvgDaily);
public record PeakHourDto(int Hour, decimal Amount, int Count);
public record PaymentReportDto(string Method, decimal Amount, int Count);
public record ReportsDto(
    DateTime From,
    DateTime To,
    decimal TotalAmount,
    int TotalCount,
    decimal AverageCheck,
    IReadOnlyList<MachineSalesReportDto> ByMachine,
    IReadOnlyList<ProductReportDto> TopProducts,
    IReadOnlyList<PeakHourDto> PeakHours,
    IReadOnlyList<PaymentReportDto> ByPayment,
    IReadOnlyList<ServiceRecordDto> Services);

// ------------------------------- Календарь обслуживания ---------------------------
public record MaintenanceEventDto(
    int MachineId,
    string MachineName,
    string ModelName,
    string Location,
    string CompanyName,
    DateTime Date,
    string Reason,      // verification / service / resource
    string State,       // overdue / soon / planned
    string Description);

public record MaintenanceMachineDto(int MachineId, string Name, string ModelName, string Location, string CompanyName, int? ResourceHours, int WorkedHours, decimal? ResourceUsedPercent, DateTime? LastVerificationDate, int? IntervalMonths, DateTime? NextVerificationDate, DateTime? NextServiceDate);

// ------------------------------- График работ -------------------------------------
public record WorkOrderDto(
    int WorkOrderId,
    string Number,
    int MachineId,
    string MachineName,
    string MachineModel,
    string Location,
    string CompanyName,
    int ModelId,
    int TypeId,
    string TypeCode,
    string TypeName,
    int StatusId,
    string StatusCode,
    string StatusName,
    int Priority,
    DateTime ScheduledDate,
    int StartHour,
    decimal DurationHours,
    decimal TravelHours,
    int? EngineerId,
    string? EngineerName,
    string? Description,
    string? RejectReason,
    DateTime CreatedAt,
    DateTime? ClosedAt)
{
    public decimal TotalHours => DurationHours + TravelHours;
}

public record WorkOrderCreateDto(int MachineId, int TypeId, int Priority, DateTime ScheduledDate, decimal? DurationHours, string? Description);
public record WorkOrderAssignDto(int? EngineerId, DateTime? Date, int? StartHour);
public record WorkOrderStatusDto(string StatusCode, string? Comment);
public class EngineerDto
{
    public int UserId { get; set; }
    public string FullName { get; set; } = "";
    public string ShortName { get; set; } = "";
    public IReadOnlyList<string> Models { get; set; } = [];
    public IReadOnlyList<int> ModelIds { get; set; } = [];
    public decimal DayHours { get; set; }
    public decimal WeekHours { get; set; }
    public bool Overloaded { get; set; }
}

public record ScheduleDto(DateTime From, DateTime To, IReadOnlyList<EngineerDto> Engineers, IReadOnlyList<WorkOrderDto> Orders, IReadOnlyList<string> Warnings);
public record AssignResultDto(int Assigned, int Moved, int Unassigned, IReadOnlyList<string> Warnings, IReadOnlyList<WorkOrderDto> Orders);

// ------------------------------- Протоколы и заметки (mobile) ---------------------
public record ProtocolCreateDto(
    int WorkOrderId,
    DateTime InspectedAt,
    Dictionary<string, string> Checklist,
    int? CounterValue,
    IReadOnlyList<string> Photos,
    string? ClientSignature);

public record ProtocolDto(
    int ProtocolId,
    int WorkOrderId,
    string WorkOrderNumber,
    int MachineId,
    string MachineName,
    string ModelName,
    string Location,
    string EngineerName,
    string ProtocolType,
    DateTime InspectedAt,
    Dictionary<string, string> Checklist,
    int? CounterValue,
    IReadOnlyList<string> Photos,
    string? ClientSignature);

public record NoteDto(int NoteId, string Title, string Body, DateTime CreatedAt, DateTime UpdatedAt, IReadOnlyList<NoteAttachmentDto> Attachments);
public record NoteAttachmentDto(int AttachmentId, string Kind, string FileName, string Content);
public record NoteCreateDto(string Title, string Body, IReadOnlyList<NoteAttachmentDto>? Attachments);

// ------------------------------- Импорт -------------------------------------------
public record ImportRowError(int Row, string Field, string Message);
public record ImportResultDto(bool Success, int TotalRows, int ValidRows, IReadOnlyList<ImportRowError> Errors, string? Message, IReadOnlyList<MachineDto>? Created);

// ------------------------------- Ошибка API ---------------------------------------
public record ApiError(string Message);
