using Vending.Shared;

namespace Vending.Web.Models;

public class LoginViewModel
{
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
    public string? Error { get; set; }
}

public class MachinesViewModel
{
    public List<MachineDto> Machines { get; set; } = [];
    public string? Search { get; set; }
}

public record CalendarResponse(DateTime From, DateTime To, List<MaintenanceEventDto> Items, List<MaintenanceEventDto> Overdue, List<MaintenanceMachineDto> Machines);
public record GenerateResult(int Created, List<WorkOrderDto> Orders);
public record CommitResult(int Updated, List<string> Warnings, List<WorkOrderDto> Orders);
public record CreateOrderResult(WorkOrderDto Order, List<string> Warnings);
public record AssignOrderResult(WorkOrderDto Order, List<string> Warnings);

public class DayCell
{
    public DateTime Date { get; set; }
    public bool InMonth { get; set; } = true;
    public bool IsToday => Date == DateTime.Today;
    public List<MaintenanceEventDto> Events { get; set; } = [];
    public string State => Events.Any(e => e.State == "overdue") ? "overdue" : Events.Any(e => e.State == "soon") ? "soon" : Events.Count > 0 ? "planned" : "";
    public string Tooltip => string.Join("\n", Events.Select(e => $"{e.MachineName} — {e.Description}\nМодель: {e.ModelName}\nМесто: {e.Location}\nФранчайзи: {e.CompanyName}"));
}

public class MonthGrid
{
    public int Year { get; set; }
    public int Month { get; set; }
    public string Title => new DateTime(Year, Month, 1).ToString("MMMM yyyy");
    public List<DayCell> Days { get; set; } = [];
    public int Planned => Days.SelectMany(d => d.Events).Count(e => e.State == "planned");
    public int Soon => Days.SelectMany(d => d.Events).Count(e => e.State == "soon");
    public int Overdue => Days.SelectMany(d => d.Events).Count(e => e.State == "overdue");
}

public class CalendarViewModel
{
    public string View { get; set; } = "month";
    public string Mode { get; set; } = "all";
    public int? MachineId { get; set; }
    public DateTime Date { get; set; } = DateTime.Today;
    public List<MaintenanceMachineDto> Machines { get; set; } = [];
    public List<MaintenanceEventDto> Overdue { get; set; } = [];
    public MonthGrid? Month { get; set; }
    public List<MonthGrid>? Year { get; set; }
    public List<DayCell>? Week { get; set; }
    public int PlannedCount { get; set; }
    public int SoonCount { get; set; }
    public int OverdueCount { get; set; }
    public string? Message { get; set; }
}

public class ScheduleViewModel
{
    public string View { get; set; } = "week";
    public DateTime Date { get; set; } = DateTime.Today;
    public int? EngineerId { get; set; }
    public ScheduleDto Data { get; set; } = new(DateTime.Today, DateTime.Today, [], [], []);
    public List<MachineDto> Machines { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
    public string? Message { get; set; }

    public DateTime WeekStart => MaintenanceHelpers.StartOfWeek(Date);
    public List<WorkOrderDto> Unassigned => Data.Orders.Where(o => o.EngineerId is null && o.StatusCode is "new" or "in_progress").ToList();
    public List<WorkOrderDto> OrdersFor(int engineerId, DateTime date) =>
        Data.Orders.Where(o => o.EngineerId == engineerId && o.ScheduledDate.Date == date.Date).OrderBy(o => o.StartHour).ToList();
    public decimal HoursFor(int engineerId, DateTime date) => OrdersFor(engineerId, date).Sum(o => o.TotalHours);
    public List<WorkOrderDto> DayOrders => Data.Orders.Where(o => o.ScheduledDate.Date == Date.Date).ToList();
}

public static class MaintenanceHelpers
{
    public static DateTime StartOfWeek(DateTime date) => date.Date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    public static MonthGrid BuildMonth(int year, int month, IEnumerable<MaintenanceEventDto> events)
    {
        var grid = new MonthGrid { Year = year, Month = month };
        var first = new DateTime(year, month, 1);
        var start = first.AddDays(-(((int)first.DayOfWeek + 6) % 7));
        var byDate = events.GroupBy(e => e.Date.Date).ToDictionary(g => g.Key, g => g.ToList());
        for (var i = 0; i < 42; i++)
        {
            var d = start.AddDays(i);
            grid.Days.Add(new DayCell { Date = d, InMonth = d.Month == month, Events = byDate.GetValueOrDefault(d.Date, []) });
        }
        return grid;
    }
}
