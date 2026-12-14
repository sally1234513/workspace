using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Vending.Api.Data;
using Vending.Api.Services;
using Vending.Shared;

namespace Vending.Api.Endpoints;

public static class WorkOrderEndpoints
{
    public static void MapWorkOrders(this IEndpointRouteBuilder app)
    {
        // ------------------------------- Календарь обслуживания ---------------------
        var maint = app.MapGroup("/api/maintenance").WithTags("Календарь обслуживания").RequireAuthorization();
        maint.MapGet("/calendar", async (AppDbContext db, DateTime? from, DateTime? to, string? machineId) =>
        {
            var today = DateTime.UtcNow.Date;
            var f = (from ?? today.AddDays(-30)).Date;
            var t = (to ?? today.AddDays(365)).Date;
            var q = db.MachineDetails.AsNoTracking();
            if (ApiResults.ParseId(machineId) is > 0 and var mid) q = q.Where(m => m.MachineId == mid);
            var machines = await q.ToListAsync();
            var all = MaintenanceService.BuildCalendar(machines, today);
            var events = all.Where(e => e.Date >= f && e.Date <= t).ToList();
            return Results.Ok(new
            {
                from = f, to = t,
                items = events,
                overdue = all.Where(e => e.State == "overdue").ToList(),
                machines = machines.Select(Map.MaintenanceMachine).ToList()
            });
        }).WithSummary("События календаря ТО (все ТА или один ТА)");
        maint.MapGet("/machines", async (AppDbContext db) =>
            Results.Ok((await db.MachineDetails.AsNoTracking().OrderBy(m => m.Name).ToListAsync()).Select(Map.MaintenanceMachine).ToList()))
            .WithSummary("ТА для фильтра календаря");

        // ------------------------------- График работ -------------------------------
        var wo = app.MapGroup("/api/work-orders").WithTags("График работ").RequireAuthorization();
        wo.MapGet("/", async (AppDbContext db, MaintenanceService svc, DateTime? from, DateTime? to, string? engineerId, string? status) =>
        {
            var f = (from ?? DateTime.UtcNow.Date.AddDays(-7)).Date;
            var t = (to ?? DateTime.UtcNow.Date.AddDays(30)).Date;
            var list = await svc.OrdersDtoAsync(f, t);
            if (ApiResults.ParseId(engineerId) is > 0 and var eid) list = list.Where(o => o.EngineerId == eid).ToList();
            if (!string.IsNullOrWhiteSpace(status)) list = list.Where(o => o.StatusCode == status).ToList();
            return Results.Ok(list);
        }).WithSummary("Список заявок");
        wo.MapGet("/types", async (AppDbContext db) =>
            Results.Ok(await db.WorkOrderTypes.AsNoTracking().Select(t => new LookupItem(t.TypeId, t.Name, t.Code)).ToListAsync())).WithSummary("Типы заявок");
        wo.MapGet("/statuses", async (AppDbContext db) =>
            Results.Ok(await db.WorkOrderStatuses.AsNoTracking().Select(s => new LookupItem(s.StatusId, s.Name, s.Code)).ToListAsync())).WithSummary("Статусы заявок");

        wo.MapPost("/", async (WorkOrderCreateDto dto, AppDbContext db, MaintenanceService svc, HttpContext ctx) =>
        {
            var m = await db.MachineDetails.AsNoTracking().FirstOrDefaultAsync(x => x.MachineId == dto.MachineId);
            if (m is null) return ApiResults.Error("ТА не найден", 404);
            var types = await db.WorkOrderTypes.AsNoTracking().ToDictionaryAsync(t => t.TypeId, t => t.Code);
            if (!types.ContainsKey(dto.TypeId)) return ApiResults.Error("Некорректный тип заявки");
            var st = await svc.StatusIdsAsync();
            var next = (await db.WorkOrders.MaxAsync(o => (int?)o.WorkOrderId) ?? 0) + 1;
            var order = new WorkOrder
            {
                Number = $"ЗН-{next:00000}", MachineId = dto.MachineId, TypeId = dto.TypeId, StatusId = st["new"],
                Priority = Math.Clamp(dto.Priority, 1, 5), ScheduledDate = dto.ScheduledDate.Date, StartHour = 9,
                DurationHours = dto.DurationHours is > 0 ? dto.DurationHours.Value : m.ServiceDurationHours, TravelHours = 2, Description = dto.Description
            };
            db.WorkOrders.Add(order);
            db.WorkOrderHistory.Add(new WorkOrderStatusHistory { WorkOrder = order, NewStatusId = st["new"], ChangedAt = DateTime.UtcNow, ChangedBy = ctx.UserId(), Comment = "Создана пользователем" });
            await db.SaveChangesAsync();

            List<string> warnings = [];
            if (types[dto.TypeId] == "emergency")
                warnings = await svc.AssignEmergencyAsync(order);

            var dtoOut = (await svc.OrdersDtoAsync(order.ScheduledDate, order.ScheduledDate)).FirstOrDefault(o => o.WorkOrderId == order.WorkOrderId);
            return Results.Json(new { order = dtoOut, warnings }, statusCode: 201);
        }).WithSummary("Создать заявку (аварийная - сразу назначается исполнитель)");

        wo.MapPost("/generate", async (DateTime? date, MaintenanceService svc) =>
        {
            var d = (date ?? DateTime.UtcNow).Date;
            var created = await svc.GenerateAsync(d);
            return Results.Ok(new { created, orders = await svc.OrdersDtoAsync(d, d.AddDays(6)) });
        }).WithSummary("Автоматически сформировать заявки на день по календарю ТО");

        wo.MapPost("/assign", async (DateTime? date, MaintenanceService svc) =>
        {
            var d = (date ?? DateTime.UtcNow).Date;
            return Results.Ok(await svc.AssignDayAsync(d));
        }).WithSummary("Распределить заявки на день между инженерами");

        wo.MapPost("/assign-week", async (DateTime? startDate, MaintenanceService svc) =>
        {
            var d = (startDate ?? DateTime.UtcNow).Date;
            return Results.Ok(await svc.AssignWeekAsync(d));
        }).WithSummary("Распределить заявки на неделю (не более 40 ч на сотрудника)");

        wo.MapPost("/commit", async (DateTime? date, MaintenanceService svc, HttpContext ctx) =>
        {
            var d = (date ?? DateTime.UtcNow).Date;
            var (updated, warnings) = await svc.CommitAsync(d, ctx.UserId());
            return Results.Ok(new { updated, warnings, orders = await svc.OrdersDtoAsync(d, d) });
        }).WithSummary("«Сформировать»: заявки -> В работе, ТА -> В ремонте/на обслуживании");

        wo.MapPut("/{id:int}/assign", async (int id, WorkOrderAssignDto dto, AppDbContext db, MaintenanceService svc) =>
        {
            var o = await db.WorkOrders.FindAsync(id);
            if (o is null) return ApiResults.Error("Заявка не найдена", 404);
            var st = await svc.StatusIdsAsync();
            if (o.StatusId == st["closed"] || o.StatusId == st["cancelled"]) return ApiResults.Error("Нельзя переназначить закрытую или отменённую заявку");
            var warnings = new List<string>();
            var date = dto.Date?.Date ?? o.ScheduledDate;

            if (dto.EngineerId is null or 0) o.EngineerId = null;
            else
            {
                var m = await db.MachineDetails.AsNoTracking().FirstAsync(x => x.MachineId == o.MachineId);
                var skills = await db.EngineerSkills.AsNoTracking().Where(s => s.UserId == dto.EngineerId).Select(s => s.ModelId).ToListAsync();
                if (!skills.Contains(m.ModelId))
                    warnings.Add($"Сотрудник не обслуживает модель «{m.ModelName}» (ТА «{m.Name}»).");
                var load = await db.WorkOrders.AsNoTracking().Where(x => x.EngineerId == dto.EngineerId && x.ScheduledDate == date && x.WorkOrderId != id && (x.StatusId == st["new"] || x.StatusId == st["in_progress"]))
                    .SumAsync(x => (decimal?)(x.DurationHours + x.TravelHours)) ?? 0;
                if (load + o.DurationHours + o.TravelHours > MaintenanceService.DailyLimit)
                    warnings.Add($"Перегрузка: у сотрудника будет {load + o.DurationHours + o.TravelHours:0.#} ч за день (лимит {MaintenanceService.DailyLimit} ч).");
                o.EngineerId = dto.EngineerId;
            }
            o.ScheduledDate = date;
            if (dto.StartHour is >= 0 and <= 23) o.StartHour = dto.StartHour.Value;
            await db.SaveChangesAsync();
            var outDto = (await svc.OrdersDtoAsync(o.ScheduledDate, o.ScheduledDate)).FirstOrDefault(x => x.WorkOrderId == id);
            return Results.Ok(new { order = outDto, warnings });
        }).WithSummary("Назначить/переназначить заявку (drag-and-drop)");

        wo.MapPost("/{id:int}/status", async (int id, WorkOrderStatusDto dto, AppDbContext db, MaintenanceService svc, HttpContext ctx) =>
        {
            var o = await db.WorkOrders.FindAsync(id);
            if (o is null) return ApiResults.Error("Заявка не найдена", 404);
            var st = await svc.StatusIdsAsync();
            if (!st.TryGetValue(dto.StatusCode, out var newStatus)) return ApiResults.Error("Некорректный статус");
            if (dto.StatusCode == "cancelled" && string.IsNullOrWhiteSpace(dto.Comment)) return ApiResults.Error("Укажите причину отмены");
            db.WorkOrderHistory.Add(new WorkOrderStatusHistory { WorkOrderId = id, OldStatusId = o.StatusId, NewStatusId = newStatus, ChangedAt = DateTime.UtcNow, ChangedBy = ctx.UserId(), Comment = dto.Comment });
            o.StatusId = newStatus;
            if (dto.StatusCode == "cancelled") o.RejectReason = dto.Comment;
            if (dto.StatusCode == "closed") o.ClosedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            var outDto = (await svc.OrdersDtoAsync(o.ScheduledDate, o.ScheduledDate)).FirstOrDefault(x => x.WorkOrderId == id);
            return Results.Ok(outDto);
        }).WithSummary("Изменить статус заявки (с историей)");

        wo.MapGet("/{id:int}/history", async (int id, AppDbContext db) =>
        {
            var st = await db.WorkOrderStatuses.AsNoTracking().ToDictionaryAsync(s => s.StatusId, s => s.Name);
            var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => $"{u.LastName} {u.FirstName.FirstOrDefault()}.");
            var list = await db.WorkOrderHistory.AsNoTracking().Where(h => h.WorkOrderId == id).OrderByDescending(h => h.ChangedAt).ToListAsync();
            return Results.Ok(list.Select(h => new
            {
                h.HistoryId, OldStatus = h.OldStatusId is null ? null : st.GetValueOrDefault(h.OldStatusId.Value),
                NewStatus = st.GetValueOrDefault(h.NewStatusId, ""), h.ChangedAt,
                ChangedBy = h.ChangedBy is null ? null : users.GetValueOrDefault(h.ChangedBy.Value), h.Comment
            }).ToList());
        }).WithSummary("История изменения статусов заявки");

        // ------------------------------- Расписание ---------------------------------
        app.MapGet("/api/schedule", async (MaintenanceService svc, DateTime? from, DateTime? to) =>
        {
            var f = (from ?? MaintenanceService.StartOfWeek(DateTime.UtcNow)).Date;
            var t = (to ?? f.AddDays(6)).Date;
            return Results.Ok(await svc.BuildScheduleAsync(f, t));
        }).WithTags("График работ").RequireAuthorization().WithSummary("Расписание сотрудников");
        app.MapGet("/api/engineers", async (MaintenanceService svc) => Results.Ok(await svc.GetEngineersAsync()))
            .WithTags("График работ").RequireAuthorization().WithSummary("Выездные инженеры и их навыки");

        // ------------------------------- Протоколы осмотра --------------------------
        var protocols = app.MapGroup("/api/protocols").WithTags("Протоколы осмотра").RequireAuthorization();
        protocols.MapPost("/", async (ProtocolCreateDto dto, AppDbContext db, MaintenanceService svc, HttpContext ctx) =>
        {
            var userId = ctx.UserId();
            if (userId is null) return ApiResults.Error("Не удалось определить пользователя", 401);
            var o = await db.WorkOrders.FindAsync(dto.WorkOrderId);
            if (o is null) return ApiResults.Error("Заявка не найдена", 404);
            if (await db.Protocols.AnyAsync(p => p.WorkOrderId == dto.WorkOrderId)) return ApiResults.Error("Протокол по этой заявке уже создан");
            if (dto.CounterValue is < 0 or > 65000) return ApiResults.Error("Показания счётчика должны быть целым числом от 0 до 65000");
            var types = await db.WorkOrderTypes.AsNoTracking().ToDictionaryAsync(t => t.TypeId, t => t.Code);
            var st = await svc.StatusIdsAsync();
            var m = await db.MachineDetails.AsNoTracking().FirstAsync(x => x.MachineId == o.MachineId);
            var user = await db.Users.AsNoTracking().FirstAsync(u => u.UserId == userId);
            var protocolType = types[o.TypeId] == "emergency" ? "emergency" : "planned";

            if (protocolType == "planned" && dto.Photos.Count < 4)
                return ApiResults.Error("Для планового ТО необходимо не менее 4 фотографий оборудования");

            var p = new InspectionProtocol
            {
                WorkOrderId = o.WorkOrderId, MachineId = o.MachineId, EngineerId = userId.Value, ProtocolType = protocolType,
                InspectedAt = dto.InspectedAt.ToUtc(), LocationName = string.IsNullOrWhiteSpace(m.LocationPlace) ? m.LocationAddress : $"{m.LocationAddress}, {m.LocationPlace}",
                ModelName = m.ModelName, EngineerName = $"{user.LastName} {user.FirstName} {user.MiddleName}".Trim(),
                Checklist = JsonSerializer.Serialize(dto.Checklist), CounterValue = dto.CounterValue,
                Photos = JsonSerializer.Serialize(dto.Photos), ClientSignature = dto.ClientSignature, CreatedAt = DateTime.UtcNow
            };
            db.Protocols.Add(p);

            // Заявка -> «Закрыта», ТА -> «Работает» (с историей статусов)
            db.WorkOrderHistory.Add(new WorkOrderStatusHistory { WorkOrderId = o.WorkOrderId, OldStatusId = o.StatusId, NewStatusId = st["closed"], ChangedAt = DateTime.UtcNow, ChangedBy = userId, Comment = "Протокол осмотра сохранён" });
            o.StatusId = st["closed"];
            o.ClosedAt = DateTime.UtcNow;
            var machine = await db.Machines.FirstAsync(x => x.MachineId == o.MachineId);
            var working = await db.MachineStatuses.AsNoTracking().Where(s => s.Code == "working").Select(s => s.StatusId).FirstAsync();
            if (machine.StatusId != working)
            {
                db.StatusHistory.Add(new MachineStatusHistory { MachineId = machine.MachineId, OldStatusId = machine.StatusId, NewStatusId = working, ChangedAt = DateTime.UtcNow, ChangedBy = userId, Reason = $"Протокол по заявке {o.Number}" });
                machine.StatusId = working;
            }
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            return Results.Json(ToDto(p, o.Number, m.Name), statusCode: 201);
        }).WithSummary("Сохранить протокол осмотра");

        protocols.MapGet("/", async (AppDbContext db, string? workOrderId) =>
        {
            var q = db.Protocols.AsNoTracking().AsQueryable();
            if (ApiResults.ParseId(workOrderId) is > 0 and var wid) q = q.Where(p => p.WorkOrderId == wid);
            var list = await q.OrderByDescending(p => p.InspectedAt).Take(100).ToListAsync();
            var orders = await db.WorkOrders.AsNoTracking().ToDictionaryAsync(o => o.WorkOrderId, o => o.Number);
            var machines = await db.MachineDetails.AsNoTracking().ToDictionaryAsync(m => m.MachineId, m => m.Name);
            return Results.Ok(list.Select(p => ToDto(p, orders.GetValueOrDefault(p.WorkOrderId, ""), machines.GetValueOrDefault(p.MachineId, ""))).ToList());
        }).WithSummary("Архив протоколов");

        protocols.MapGet("/{id:int}/pdf", async (int id, AppDbContext db, PdfService pdf) =>
        {
            var p = await db.Protocols.AsNoTracking().FirstOrDefaultAsync(x => x.ProtocolId == id);
            if (p is null) return ApiResults.Error("Протокол не найден", 404);
            var number = await db.WorkOrders.AsNoTracking().Where(o => o.WorkOrderId == p.WorkOrderId).Select(o => o.Number).FirstAsync();
            var name = await db.MachineDetails.AsNoTracking().Where(m => m.MachineId == p.MachineId).Select(m => m.Name).FirstAsync();
            return Results.File(pdf.Protocol(ToDto(p, number, name)), "application/pdf", $"protocol_{p.ProtocolId}.pdf");
        }).WithSummary("PDF протокола");

        // ------------------------------- Заметки инженера ---------------------------
        var notes = app.MapGroup("/api/notes").WithTags("Заметки").RequireAuthorization();
        notes.MapGet("/", async (AppDbContext db, HttpContext ctx) =>
        {
            var id = ctx.UserId();
            var list = await db.Notes.AsNoTracking().Include(n => n.Attachments).Where(n => n.UserId == id)
                .OrderByDescending(n => n.UpdatedAt).ToListAsync();
            return Results.Ok(list.Select(ToNoteDto).ToList());
        }).WithSummary("Заметки текущего пользователя");
        notes.MapPost("/", async (NoteCreateDto dto, AppDbContext db, HttpContext ctx) =>
        {
            var id = ctx.UserId();
            if (id is null) return ApiResults.Error("Не удалось определить пользователя", 401);
            if (string.IsNullOrWhiteSpace(dto.Title)) return ApiResults.Error("Укажите заголовок заметки");
            var n = new Note { UserId = id.Value, Title = dto.Title.Trim(), Body = dto.Body, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
            foreach (var a in dto.Attachments ?? [])
                n.Attachments.Add(new NoteAttachment { Kind = a.Kind, FileName = a.FileName, Content = a.Content, CreatedAt = DateTime.UtcNow });
            db.Notes.Add(n);
            await db.SaveChangesAsync();
            return Results.Json(ToNoteDto(n), statusCode: 201);
        }).WithSummary("Создать заметку (синхронизация с сервером)");
        notes.MapDelete("/{id:int}", async (int id, AppDbContext db, HttpContext ctx) =>
        {
            var n = await db.Notes.FirstOrDefaultAsync(x => x.NoteId == id && x.UserId == ctx.UserId());
            if (n is null) return ApiResults.Error("Заметка не найдена", 404);
            db.Notes.Remove(n);
            await db.SaveChangesAsync();
            return Results.Ok(new { message = "Заметка удалена" });
        }).WithSummary("Удалить заметку");
    }

    private static ProtocolDto ToDto(InspectionProtocol p, string number, string machineName) => new(
        p.ProtocolId, p.WorkOrderId, number, p.MachineId, machineName, p.ModelName, p.LocationName, p.EngineerName,
        p.ProtocolType, p.InspectedAt,
        JsonSerializer.Deserialize<Dictionary<string, string>>(p.Checklist) ?? new(),
        p.CounterValue,
        JsonSerializer.Deserialize<List<string>>(p.Photos) ?? [],
        p.ClientSignature);

    private static NoteDto ToNoteDto(Note n) => new(n.NoteId, n.Title, n.Body, n.CreatedAt, n.UpdatedAt,
        n.Attachments.Select(a => new NoteAttachmentDto(a.AttachmentId, a.Kind, a.FileName, a.Content)).ToList());
}
