using Microsoft.EntityFrameworkCore;
using Vending.Api.Data;
using Vending.Shared;

namespace Vending.Api.Services;

// =====================================================================================
//  Календарь технического обслуживания и планирование графика работ
//  (распределение заявок между выездными инженерами)
// =====================================================================================
public class MaintenanceService(AppDbContext db)
{
    public const int DailyLimit = 10;      // не более 10 часов в день на сотрудника
    public const int WeeklyLimit = 40;     // не более 40 часов в неделю
    public const int AvgDailyHours = 8;    // средняя наработка ТА в сутки (для прогноза по ресурсу)
    public const int SoonDays = 5;         // «приближающийся срок» - менее 5 дней

    // ------------------------------- Календарь --------------------------------------
    public static List<MaintenanceEventDto> BuildCalendar(IEnumerable<MachineDetailView> machines, DateTime today)
    {
        var list = new List<MaintenanceEventDto>();
        foreach (var m in machines)
        {
            // Плановое ТО по межповерочному интервалу: дата последней проверки + интервал
            if (m.NextVerificationDate is { } nv)
                list.Add(Event(m, nv, "verification",
                    $"Плановая поверка: {Map.FormatDate(m.LastVerificationDate)} + {m.VerificationIntervalMonths} мес.", today));

            if (m.NextServiceDate is { } ns)
                list.Add(Event(m, ns, "service", "Плановое техническое обслуживание", today));

            // ТО по наработке: планируется при достижении 80-90 % ресурса
            if (m.ResourceHours is > 0)
            {
                var used = m.WorkedHours * 100.0 / m.ResourceHours.Value;
                if (used >= 80)
                {
                    var left = 0.9 * m.ResourceHours.Value - m.WorkedHours;
                    var date = today.AddDays((int)Math.Ceiling(left / AvgDailyHours));
                    list.Add(Event(m, date, "resource",
                        $"Наработка {m.WorkedHours} из {m.ResourceHours} ч ({used:0.#} %)", today));
                }
            }
        }
        return list.OrderBy(e => e.Date).ThenBy(e => e.MachineName).ToList();
    }

    private static MaintenanceEventDto Event(MachineDetailView m, DateTime date, string reason, string description, DateTime today)
    {
        var state = date < today ? "overdue" : date <= today.AddDays(SoonDays) ? "soon" : "planned";
        return new MaintenanceEventDto(m.MachineId, m.Name, m.ModelName, m.LocationAddress, m.CompanyName,
            date, reason, state, description);
    }

    public static DateTime StartOfWeek(DateTime date)
    {
        var diff = ((int)date.DayOfWeek + 6) % 7; // понедельник
        return date.Date.AddDays(-diff);
    }

    // ------------------------------- Формирование заявок ---------------------------
    public async Task<int> GenerateAsync(DateTime date)
    {
        var today = DateTime.UtcNow.Date;
        var machines = await db.MachineDetails.AsNoTracking().ToListAsync();
        var openIds = await db.WorkOrders.AsNoTracking()
            .Join(db.WorkOrderStatuses.AsNoTracking(), o => o.StatusId, s => s.StatusId, (o, s) => new { o.MachineId, s.Code })
            .Where(x => x.Code == "new" || x.Code == "in_progress")
            .Select(x => x.MachineId).Distinct().ToListAsync();

        var typeIds = await db.WorkOrderTypes.AsNoTracking().ToDictionaryAsync(t => t.Code, t => t.TypeId);
        var newStatusId = await db.WorkOrderStatuses.AsNoTracking().Where(s => s.Code == "new").Select(s => s.StatusId).FirstAsync();
        var nextNumber = await db.WorkOrders.MaxAsync(o => (int?)o.WorkOrderId) ?? 0;
        var created = 0;

        var candidates = BuildCalendar(machines, today)
            .Where(e => e.Date <= date.AddDays(SoonDays) && !openIds.Contains(e.MachineId))
            .GroupBy(e => e.MachineId)
            .Select(g => g.OrderBy(e => e.Date).First());

        foreach (var ev in candidates)
        {
            var m = machines.First(x => x.MachineId == ev.MachineId);
            var isEmergency = m.StatusCode == "broken";
            nextNumber++;
            var order = new WorkOrder
            {
                Number = $"ЗН-{nextNumber:00000}",
                MachineId = ev.MachineId,
                TypeId = typeIds[isEmergency ? "emergency" : "planned"],
                StatusId = newStatusId,
                Priority = ev.State == "overdue" ? 2 : 3,
                ScheduledDate = ev.Date < date ? date : ev.Date,
                StartHour = 9,
                DurationHours = m.ServiceDurationHours,
                TravelHours = 2,
                Description = ev.Description
            };
            db.WorkOrders.Add(order);
            db.WorkOrderHistory.Add(new WorkOrderStatusHistory
            {
                WorkOrder = order,
                NewStatusId = newStatusId,
                ChangedAt = DateTime.UtcNow,
                Comment = "Создана автоматически по календарю ТО"
            });
            created++;
        }
        await db.SaveChangesAsync();
        return created;
    }

    // ------------------------------- Распределение на день --------------------------
    public async Task<AssignResultDto> AssignDayAsync(DateTime date)
    {
        var today = DateTime.UtcNow.Date;
        var types = await db.WorkOrderTypes.AsNoTracking().ToDictionaryAsync(t => t.TypeId, t => t.Code);
        var st = await StatusIdsAsync();
        var weekStart = StartOfWeek(date);
        var weekEnd = weekStart.AddDays(7);

        var orders = await db.WorkOrders.Where(o => o.ScheduledDate >= weekStart && o.ScheduledDate < weekEnd).ToListAsync();
        var active = orders.Where(o => o.StatusId == st["new"] || o.StatusId == st["in_progress"]).ToList();
        var machines = await db.MachineDetails.AsNoTracking().ToDictionaryAsync(m => m.MachineId);
        var engineers = await GetEngineersAsync();
        var warnings = new List<string>();
        int assigned = 0, moved = 0;

        var dayLoad = engineers.ToDictionary(e => e.UserId, e => active.Where(o => o.EngineerId == e.UserId && o.ScheduledDate == date).Sum(o => o.DurationHours + o.TravelHours));
        var weekLoad = engineers.ToDictionary(e => e.UserId, e => active.Where(o => o.EngineerId == e.UserId).Sum(o => o.DurationHours + o.TravelHours));

        var queue = active.Where(o => o.ScheduledDate == date && o.EngineerId is null)
            .OrderBy(o => types[o.TypeId] == "emergency" ? 0 : 1)
            .ThenBy(o => o.Priority)
            .ThenByDescending(o => o.DurationHours)
            .ToList();

        foreach (var o in queue)
        {
            var m = machines[o.MachineId];
            var candidates = engineers.Where(e => e.ModelIds.Contains(m.ModelId)).ToList();
            if (candidates.Count == 0)
            {
                warnings.Add($"Нет доступных сотрудников, которые могут обслуживать ТА «{m.Name}» (модель {m.ModelName}).");
                continue;
            }
            var total = o.DurationHours + o.TravelHours;
            var isEmergency = types[o.TypeId] == "emergency";

            var eng = isEmergency
                ? candidates.OrderBy(e => dayLoad[e.UserId]).First()
                : candidates.Where(e => dayLoad[e.UserId] + total <= DailyLimit && weekLoad[e.UserId] + total <= WeeklyLimit)
                    .OrderBy(e => dayLoad[e.UserId]).ThenBy(e => weekLoad[e.UserId]).FirstOrDefault();

            if (eng is null)
            {
                warnings.Add($"Нет свободного инженера для ТА «{m.Name}» на {date:dd.MM.yyyy}: превышен лимит {DailyLimit} ч/день или {WeeklyLimit} ч/неделю.");
                continue;
            }

            o.EngineerId = eng.UserId;
            dayLoad[eng.UserId] += total;
            weekLoad[eng.UserId] += total;
            assigned++;

            if (dayLoad[eng.UserId] > DailyLimit)
            {
                // Перегрузка сотрудника: часть плановых задач переносится на следующие дни
                var movable = active.Where(x => x.EngineerId == eng.UserId && x.ScheduledDate == date && x.WorkOrderId != o.WorkOrderId && types[x.TypeId] != "emergency")
                    .OrderByDescending(x => x.Priority).ThenBy(x => x.DurationHours).ToList();
                foreach (var mv in movable)
                {
                    if (dayLoad[eng.UserId] <= DailyLimit) break;
                    var t = mv.DurationHours + mv.TravelHours;
                    var target = date.AddDays(1);
                    while (active.Where(x => x.EngineerId == eng.UserId && x.ScheduledDate == target).Sum(x => x.DurationHours + x.TravelHours) + t > DailyLimit)
                        target = target.AddDays(1);
                    mv.ScheduledDate = target;
                    dayLoad[eng.UserId] -= t;
                    moved++;
                }
                warnings.Add($"Перегрузка: {eng.ShortName} — {moved} задач(и) перенесено на следующие дни.");
            }
        }

        // Время начала выездов: последовательно с 9:00
        foreach (var eng in engineers)
        {
            var list = active.Where(o => o.EngineerId == eng.UserId && o.ScheduledDate == date)
                .OrderBy(o => types[o.TypeId] == "emergency" ? 0 : 1).ThenBy(o => o.Priority).ThenBy(o => o.StartHour).ToList();
            var hour = 9;
            foreach (var o in list)
            {
                if (o.StartHour < hour) o.StartHour = hour;
                hour = o.StartHour + (int)Math.Ceiling(o.DurationHours + o.TravelHours);
            }
        }

        await db.SaveChangesAsync();
        return new AssignResultDto(assigned, moved, queue.Count - assigned, warnings, await OrdersDtoAsync(date, date));
    }

    public async Task<AssignResultDto> AssignWeekAsync(DateTime start)
    {
        var from = StartOfWeek(start);
        var all = new List<string>();
        int assigned = 0, moved = 0, unassigned = 0;
        for (var d = from; d < from.AddDays(7); d = d.AddDays(1))
        {
            var r = await AssignDayAsync(d);
            assigned += r.Assigned; moved += r.Moved; unassigned += r.Unassigned;
            all.AddRange(r.Warnings);
        }
        return new AssignResultDto(assigned, moved, unassigned, all.Distinct().ToList(), await OrdersDtoAsync(from, from.AddDays(6)));
    }

    // Аварийная заявка: исполнитель назначается в тот же день, плановые задачи переносятся
    public async Task<List<string>> AssignEmergencyAsync(WorkOrder order)
    {
        var today = DateTime.UtcNow.Date;
        order.ScheduledDate = today;
        order.Priority = 1;
        var types = await db.WorkOrderTypes.AsNoTracking().ToDictionaryAsync(t => t.TypeId, t => t.Code);
        var st = await StatusIdsAsync();
        var m = await db.MachineDetails.AsNoTracking().FirstAsync(x => x.MachineId == order.MachineId);
        var engineers = await GetEngineersAsync();
        var warnings = new List<string>();

        var active = await db.WorkOrders.Where(o => o.StatusId == st["new"] || o.StatusId == st["in_progress"]).ToListAsync();
        var candidates = engineers.Where(e => e.ModelIds.Contains(m.ModelId)).ToList();
        if (candidates.Count == 0)
        {
            warnings.Add($"Нет доступных сотрудников, которые могут обслуживать ТА «{m.Name}» (модель {m.ModelName}).");
            await db.SaveChangesAsync();
            return warnings;
        }

        var eng = candidates
            .OrderBy(e => active.Where(o => o.EngineerId == e.UserId && o.ScheduledDate == today).Sum(o => o.DurationHours + o.TravelHours))
            .First();
        order.EngineerId = eng.UserId;
        order.StartHour = 9;

        var total = order.DurationHours + order.TravelHours;
        var load = active.Where(o => o.EngineerId == eng.UserId && o.ScheduledDate == today).Sum(o => o.DurationHours + o.TravelHours) + total;
        var moved = 0;
        if (load > DailyLimit)
        {
            var movable = active.Where(o => o.EngineerId == eng.UserId && o.ScheduledDate == today && types[o.TypeId] != "emergency")
                .OrderByDescending(o => o.Priority).ThenBy(o => o.DurationHours).ToList();
            foreach (var mv in movable)
            {
                if (load <= DailyLimit) break;
                var t = mv.DurationHours + mv.TravelHours;
                var target = today.AddDays(1);
                while (active.Where(x => x.EngineerId == eng.UserId && x.ScheduledDate == target).Sum(x => x.DurationHours + x.TravelHours) + t > DailyLimit)
                    target = target.AddDays(1);
                mv.ScheduledDate = target;
                load -= t;
                moved++;
            }
        }

        db.Notifications.Add(new Notification
        {
            MachineId = m.MachineId,
            UserId = eng.UserId,
            Level = "critical",
            Title = "Аварийная заявка",
            Message = $"{order.Number}: {m.Name} — назначено на {today:dd.MM.yyyy} ({eng.ShortName})",
            Source = "server",
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        if (moved > 0) warnings.Add($"Перегрузка: {eng.ShortName} — {moved} плановых задач перенесено на следующие дни.");
        return warnings;
    }

    // «Сформировать»: заявки -> «В работе», оборудование -> «В ремонте/на обслуживании»
    public async Task<(int Updated, List<string> Warnings)> CommitAsync(DateTime date, int? userId)
    {
        var warnings = new List<string>();
        var st = await StatusIdsAsync();
        var orders = await db.WorkOrders.Where(o => o.ScheduledDate == date && o.StatusId == st["new"]).ToListAsync();
        var inProgress = st["in_progress"];
        var serviceStatus = await db.MachineStatuses.AsNoTracking().Where(s => s.Code == "service").Select(s => s.StatusId).FirstAsync();
        var machines = await db.Machines.Where(m => orders.Select(o => o.MachineId).Contains(m.MachineId)).ToDictionaryAsync(m => m.MachineId);
        var names = await db.MachineDetails.AsNoTracking().Where(m => machines.Keys.Contains(m.MachineId)).ToDictionaryAsync(m => m.MachineId, m => m.Name);
        int updated = 0;

        foreach (var o in orders)
        {
            if (o.EngineerId is null)
            {
                warnings.Add($"Заявка {o.Number} ({(names.TryGetValue(o.MachineId, out var n) ? n : "")}) не имеет исполнителя и не переведена в работу.");
                continue;
            }
            db.WorkOrderHistory.Add(new WorkOrderStatusHistory { WorkOrderId = o.WorkOrderId, OldStatusId = o.StatusId, NewStatusId = inProgress, ChangedAt = DateTime.UtcNow, ChangedBy = userId, Comment = "Расписание подтверждено" });
            o.StatusId = inProgress;

            var m = machines[o.MachineId];
            if (m.StatusId != serviceStatus)
            {
                db.StatusHistory.Add(new MachineStatusHistory { MachineId = m.MachineId, OldStatusId = m.StatusId, NewStatusId = serviceStatus, ChangedAt = DateTime.UtcNow, ChangedBy = userId, Reason = $"Заявка {o.Number}" });
                m.StatusId = serviceStatus;
            }
            updated++;
        }
        await db.SaveChangesAsync();
        return (updated, warnings);
    }

    public async Task<Dictionary<string, int>> StatusIdsAsync() =>
        await db.WorkOrderStatuses.AsNoTracking().ToDictionaryAsync(s => s.Code, s => s.StatusId);

    // ------------------------------- Расписание -------------------------------------
    public async Task<ScheduleDto> BuildScheduleAsync(DateTime from, DateTime to)
    {
        var engineers = await GetEngineersAsync();
        var orders = await OrdersDtoAsync(from, to);
        var warnings = new List<string>();
        foreach (var e in engineers)
        {
            var dayHours = orders.Where(o => o.EngineerId == e.UserId).GroupBy(o => o.ScheduledDate)
                .Select(g => (Date: g.Key, Hours: g.Sum(x => x.TotalHours))).ToList();
            var weekHours = orders.Where(o => o.EngineerId == e.UserId).Sum(o => o.TotalHours);
            var over = dayHours.Where(d => d.Hours > DailyLimit).ToList();
            e.DayHours = dayHours.Sum(d => d.Hours);
            e.WeekHours = weekHours;
            e.Overloaded = over.Count > 0;
            foreach (var d in over)
                warnings.Add($"Перегрузка: {e.ShortName} — {d.Hours:0.#} ч на {d.Date:dd.MM.yyyy} (лимит {DailyLimit} ч/день).");
        }
        var unassigned = orders.Count(o => o.EngineerId is null && o.StatusCode is "new" or "in_progress");
        if (unassigned > 0) warnings.Add($"Не распределено заявок: {unassigned}.");
        return new ScheduleDto(from, to, engineers, orders, warnings);
    }

    public async Task<List<EngineerDto>> GetEngineersAsync()
    {
        var users = await db.Users.AsNoTracking().Include(u => u.Role).Include(u => u.Skills)
            .Where(u => u.IsActive && u.Role!.Code == "engineer").ToListAsync();
        var models = await db.MachineModels.AsNoTracking().ToDictionaryAsync(m => m.ModelId, m => m.Name);
        return users.Select(u => new EngineerDto
        {
            UserId = u.UserId,
            FullName = $"{u.LastName} {u.FirstName} {u.MiddleName}".Trim(),
            ShortName = $"{u.LastName} {u.FirstName.FirstOrDefault()}.{(u.MiddleName is null ? "" : u.MiddleName.FirstOrDefault() + ".")}",
            Models = u.Skills.Select(s => models.GetValueOrDefault(s.ModelId, "")).Where(n => n != "").ToList(),
            ModelIds = u.Skills.Select(s => s.ModelId).ToArray()
        }).ToList();
    }

    public async Task<List<WorkOrderDto>> OrdersDtoAsync(DateTime from, DateTime to)
    {
        var orders = await db.WorkOrders.AsNoTracking()
            .Where(o => o.ScheduledDate >= from && o.ScheduledDate <= to)
            .OrderBy(o => o.ScheduledDate).ThenBy(o => o.StartHour).ToListAsync();
        if (orders.Count == 0) return [];
        var machines = await db.MachineDetails.AsNoTracking()
            .Where(m => orders.Select(o => o.MachineId).Contains(m.MachineId)).ToDictionaryAsync(m => m.MachineId);
        var types = await db.WorkOrderTypes.AsNoTracking().ToDictionaryAsync(t => t.TypeId);
        var statuses = await db.WorkOrderStatuses.AsNoTracking().ToDictionaryAsync(s => s.StatusId);
        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => $"{u.LastName} {u.FirstName.FirstOrDefault()}.");
        return orders.Select(o => Map.WorkOrder(o, machines[o.MachineId], types[o.TypeId].Code, types[o.TypeId].Name,
            statuses[o.StatusId].Code, statuses[o.StatusId].Name, o.EngineerId is null ? null : users.GetValueOrDefault(o.EngineerId.Value))).ToList();
    }
}
