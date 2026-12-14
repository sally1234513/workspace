using SQLite;
using Vending.Shared;

namespace Vending.Mobile.Models;

/// <summary>Кэш нарядов в локальной БД (оффлайн-режим).</summary>
public class LocalOrder
{
    [PrimaryKey] public int WorkOrderId { get; set; }
    public string Number { get; set; } = "";
    public int MachineId { get; set; }
    public string MachineName { get; set; } = "";
    public string MachineModel { get; set; } = "";
    public string Location { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public int ModelId { get; set; }
    public int TypeId { get; set; }
    public string TypeCode { get; set; } = "";
    public string TypeName { get; set; } = "";
    public int StatusId { get; set; }
    public string StatusCode { get; set; } = "";
    public string StatusName { get; set; } = "";
    public int Priority { get; set; }
    public DateTime ScheduledDate { get; set; }
    public int StartHour { get; set; }
    public double DurationHours { get; set; }
    public double TravelHours { get; set; }
    public int? EngineerId { get; set; }
    public string? EngineerName { get; set; }
    public string? Description { get; set; }
    public string? RejectReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ClosedAt { get; set; }

    public static LocalOrder From(WorkOrderDto o) => new()
    {
        WorkOrderId = o.WorkOrderId, Number = o.Number, MachineId = o.MachineId, MachineName = o.MachineName,
        MachineModel = o.MachineModel, Location = o.Location, CompanyName = o.CompanyName, ModelId = o.ModelId,
        TypeId = o.TypeId, TypeCode = o.TypeCode, TypeName = o.TypeName, StatusId = o.StatusId, StatusCode = o.StatusCode,
        StatusName = o.StatusName, Priority = o.Priority, ScheduledDate = o.ScheduledDate, StartHour = o.StartHour,
        DurationHours = (double)o.DurationHours, TravelHours = (double)o.TravelHours, EngineerId = o.EngineerId,
        EngineerName = o.EngineerName, Description = o.Description, RejectReason = o.RejectReason, CreatedAt = o.CreatedAt, ClosedAt = o.ClosedAt
    };

    public WorkOrderDto ToDto() => new(
        WorkOrderId, Number, MachineId, MachineName, MachineModel, Location, CompanyName, ModelId, TypeId, TypeCode, TypeName,
        StatusId, StatusCode, StatusName, Priority, ScheduledDate, StartHour, (decimal)DurationHours, (decimal)TravelHours,
        EngineerId, EngineerName, Description, RejectReason, CreatedAt, ClosedAt);
}

/// <summary>Заметка (локальная копия; синхронизируется с сервером).</summary>
public class LocalNote
{
    [PrimaryKey, AutoIncrement] public int Id { get; set; }
    public int? ServerId { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string AttachmentsJson { get; set; } = "[]";
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    public bool IsSynced { get; set; }
}

/// <summary>Очередь действий, выполненных оффлайн (применяются при появлении сети).</summary>
public class PendingAction
{
    [PrimaryKey, AutoIncrement] public int Id { get; set; }
    public string Kind { get; set; } = "";      // accept / reject / protocol / note
    public int WorkOrderId { get; set; }
    public string Payload { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Сохранённый протокол осмотра и путь к локальному PDF.</summary>
public class LocalProtocol
{
    [PrimaryKey, AutoIncrement] public int Id { get; set; }
    public int? ServerId { get; set; }
    public int WorkOrderId { get; set; }
    public string Number { get; set; } = "";
    public string MachineName { get; set; } = "";
    public DateTime InspectedAt { get; set; } = DateTime.Now;
    public string PdfPath { get; set; } = "";
    public string ChecklistJson { get; set; } = "{}";
}
