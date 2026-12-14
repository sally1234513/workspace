using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Vending.Api.Data;
using Vending.Api.Services;
using Vending.Shared;

namespace Vending.Api.Endpoints;

public static class MachineEndpoints
{
    public static void MapMachines(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/machines").WithTags("Торговые автоматы").RequireAuthorization();

        g.MapGet("/", async (AppDbContext db, string? search, string? companyId, string? statusId, string? page, string? pageSize, string? sort) =>
        {
            var q = Filter(db.MachineDetails.AsNoTracking(), search, ApiResults.ParseId(companyId), ApiResults.ParseId(statusId));
            var total = await q.CountAsync();
            q = sort switch
            {
                "name" => q.OrderBy(m => m.Name),
                "revenue" => q.OrderByDescending(m => m.TotalRevenue),
                "date" => q.OrderByDescending(m => m.CommissionedDate),
                _ => q.OrderBy(m => m.MachineId)
            };
            var p = Math.Max(1, ApiResults.ParseId(page) ?? 1);
            var ps = Math.Clamp(ApiResults.ParseId(pageSize) ?? 10, 1, 500);
            var items = await q.Skip((p - 1) * ps).Take(ps).ToListAsync();
            return Results.Ok(new PagedResult<MachineDto>(items.Select(Map.Machine).ToList(), total, p, ps));
        }).WithSummary("Список ТА (поиск, фильтр, пагинация)");

        g.MapGet("/dictionaries", async (AppDbContext db) =>
        {
            var modems = await db.Modems.AsNoTracking().Where(m => m.IsActive)
                .Where(m => !db.Machines.Any(x => x.ModemId == m.ModemId && !x.IsDeleted))
                .OrderBy(m => m.Imei).Select(m => new LookupItem(m.ModemId, m.Imei, m.Model)).ToListAsync();
            var engineers = await db.Users.AsNoTracking().Include(u => u.Role)
                .Where(u => u.IsActive && u.Role!.Code == "engineer")
                .Select(u => new LookupItem(u.UserId, u.LastName + " " + u.FirstName + (u.MiddleName == null ? "" : " " + u.MiddleName), u.Email)).ToListAsync();
            return Results.Ok(new DictionariesDto(
                await db.Companies.AsNoTracking().OrderBy(c => c.Name).Select(c => new LookupItem(c.CompanyId, c.Name, c.Kind)).ToListAsync(),
                await db.MachineModels.AsNoTracking().OrderBy(m => m.Name).Select(m => new LookupItem(m.ModelId, m.Name, m.Category)).ToListAsync(),
                await db.MachineStatuses.AsNoTracking().OrderBy(s => s.StatusId).Select(s => new LookupItem(s.StatusId, s.Name, s.Color)).ToListAsync(),
                await db.MachineTypes.AsNoTracking().OrderBy(t => t.Name).Select(t => new LookupItem(t.MachineTypeId, t.Name, "")).ToListAsync(),
                await db.ConnectionTypes.AsNoTracking().OrderBy(t => t.ConnectionTypeId).Select(t => new LookupItem(t.ConnectionTypeId, t.Name, "")).ToListAsync(),
                await db.Countries.AsNoTracking().OrderBy(c => c.Name).Select(c => new LookupItem(c.CountryId, c.Name, c.IsoCode)).ToListAsync(),
                await db.Manufacturers.AsNoTracking().OrderBy(m => m.Name).Select(m => new LookupItem(m.ManufacturerId, m.Name, "")).ToListAsync(),
                modems, engineers,
                await db.UserRoles.AsNoTracking().OrderBy(r => r.RoleId).Select(r => new LookupItem(r.RoleId, r.Name, r.Code)).ToListAsync(),
                await db.PaymentMethods.AsNoTracking().OrderBy(p => p.PaymentMethodId).Select(p => new LookupItem(p.PaymentMethodId, p.Name, p.Code)).ToListAsync()));
        }).WithSummary("Справочники для форм");

        g.MapGet("/{id:int}", async (int id, AppDbContext db) =>
        {
            var v = await db.MachineDetails.AsNoTracking().FirstOrDefaultAsync(m => m.MachineId == id);
            if (v is null) return ApiResults.Error("ТА не найден", 404);
            var names = await db.MachineDetails.AsNoTracking().ToDictionaryAsync(m => m.MachineId, m => m.Name);
            var statuses = await db.MachineStatuses.AsNoTracking().ToDictionaryAsync(s => s.StatusId, s => s.Name);
            var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => $"{u.LastName} {u.FirstName.FirstOrDefault()}.");
            var inv = await db.InventoryStatus.AsNoTracking().Where(i => i.MachineId == id).OrderBy(i => i.SlotCode).ToListAsync();
            var eq = await db.MachineEquipment.AsNoTracking().Where(e => e.MachineId == id)
                .Join(db.EquipmentTypes.AsNoTracking(), e => e.EquipmentTypeId, t => t.EquipmentTypeId, (e, t) => new EquipmentDto(t.EquipmentTypeId, t.Name, e.SerialNumber, e.IsOk)).ToListAsync();
            var ev = await db.Events.AsNoTracking().Where(e => e.MachineId == id).OrderByDescending(e => e.CreatedAt).Take(20).ToListAsync();
            var hist = await db.StatusHistory.AsNoTracking().Where(h => h.MachineId == id).OrderByDescending(h => h.ChangedAt).Take(20).ToListAsync();
            var srv = await db.ServiceRecords.AsNoTracking().Where(s => s.MachineId == id).OrderByDescending(s => s.ServiceDate).Take(20).ToListAsync();
            return Results.Ok(new MachineDetailsDto(Map.Machine(v), inv.Select(Map.Inventory).ToList(), eq,
                ev.Select(e => Map.Event(e, v.Name)).ToList(),
                hist.Select(h => new StatusHistoryDto(h.HistoryId, h.MachineId,
                    h.OldStatusId is null ? null : statuses.GetValueOrDefault(h.OldStatusId.Value),
                    statuses.GetValueOrDefault(h.NewStatusId, ""), h.ChangedAt,
                    h.ChangedBy is null ? null : users.GetValueOrDefault(h.ChangedBy.Value), h.Reason)).ToList(),
                srv.Select(s => Map.Service(s, v.Name, users.GetValueOrDefault(s.PerformerId, ""))).ToList()));
        }).WithSummary("Карточка ТА");

        g.MapPost("/", async (MachineEditDto dto, AppDbContext db, HttpContext ctx) =>
        {
            var error = await ValidateAsync(dto, db, null);
            if (error is not null) return ApiResults.Error(error);
            var m = new VendingMachine { CreatedDate = DateTime.UtcNow.Date };
            Apply(m, dto);
            db.Machines.Add(m);
            try
            {
                await db.SaveChangesAsync();
                db.StatusHistory.Add(new MachineStatusHistory { MachineId = m.MachineId, OldStatusId = null, NewStatusId = m.StatusId, ChangedAt = DateTime.UtcNow, ChangedBy = ctx.UserId(), Reason = "Добавление ТА в систему" });
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            var v = await db.MachineDetails.AsNoTracking().FirstAsync(x => x.MachineId == m.MachineId);
            return Results.Json(Map.Machine(v), statusCode: 201);
        }).WithSummary("Добавить ТА");

        g.MapPut("/{id:int}", async (int id, MachineEditDto dto, AppDbContext db, HttpContext ctx) =>
        {
            var m = await db.Machines.FirstOrDefaultAsync(x => x.MachineId == id && !x.IsDeleted);
            if (m is null) return ApiResults.Error("ТА не найден", 404);
            var error = await ValidateAsync(dto, db, id);
            if (error is not null) return ApiResults.Error(error);
            var oldStatus = m.StatusId;
            Apply(m, dto);
            try
            {
                if (oldStatus != m.StatusId)
                    db.StatusHistory.Add(new MachineStatusHistory { MachineId = m.MachineId, OldStatusId = oldStatus, NewStatusId = m.StatusId, ChangedAt = DateTime.UtcNow, ChangedBy = ctx.UserId(), Reason = "Изменение статуса пользователем" });
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            var v = await db.MachineDetails.AsNoTracking().FirstAsync(x => x.MachineId == m.MachineId);
            return Results.Ok(Map.Machine(v));
        }).WithSummary("Редактировать ТА");

        g.MapDelete("/{id:int}", async (int id, AppDbContext db) =>
        {
            var m = await db.Machines.FirstOrDefaultAsync(x => x.MachineId == id && !x.IsDeleted);
            if (m is null) return ApiResults.Error("ТА не найден", 404);
            m.IsDeleted = true;
            m.ModemId = null; // модем освобождается
            await db.SaveChangesAsync();
            return Results.Ok(new { message = "ТА удалён" });
        }).WithSummary("Удалить ТА");

        g.MapPost("/{id:int}/unbind-modem", async (int id, AppDbContext db) =>
        {
            var m = await db.Machines.FirstOrDefaultAsync(x => x.MachineId == id && !x.IsDeleted);
            if (m is null) return ApiResults.Error("ТА не найден", 404);
            if (m.ModemId is null) return ApiResults.Error("К ТА не привязан модем");
            m.ModemId = null;
            await db.SaveChangesAsync();
            var v = await db.MachineDetails.AsNoTracking().FirstAsync(x => x.MachineId == id);
            return Results.Ok(Map.Machine(v));
        }).WithSummary("Отвязать модем от ТА");

        g.MapGet("/export", async (AppDbContext db, PdfService pdf, string? format, string? search, string? companyId, string? statusId) =>
        {
            var items = await Filter(db.MachineDetails.AsNoTracking(), search, ApiResults.ParseId(companyId), ApiResults.ParseId(statusId)).OrderBy(m => m.MachineId).ToListAsync();
            var dtos = items.Select(Map.Machine).ToList();
            var fmt = (format ?? "csv").ToLower();
            if (fmt == "pdf")
                return Results.File(pdf.MachineList(dtos), "application/pdf", "machines.pdf");
            if (fmt == "html")
                return Results.File(Encoding.UTF8.GetBytes(HtmlExport(dtos)), "text/html; charset=utf-8", "machines.html");
            var csv = new StringBuilder();
            csv.AppendLine("ID;Название;Модель;Компания;Модем;Адрес/Место;В работе с;Статус;Серийный номер;Инвентарный номер;Совокупный доход");
            foreach (var m in dtos)
                csv.AppendLine(string.Join(';', new[]
                {
                    m.MachineId.ToString(), Esc(m.Name), Esc(m.ModelName), Esc(m.CompanyName), m.ModemImei ?? "-1",
                    Esc($"{m.LocationAddress}{(string.IsNullOrWhiteSpace(m.LocationPlace) ? "" : ", " + m.LocationPlace)}"),
                    m.CommissionedDate.ToString("dd.MM.yyyy"), Esc(m.StatusName), Esc(m.SerialNumber), Esc(m.InventoryNumber),
                    m.TotalRevenue.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                }));
            return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv; charset=utf-8", "machines.csv");
        }).WithSummary("Экспорт списка ТА в CSV / HTML / PDF");

        g.MapPost("/import", async (HttpRequest request, MachineImportService import) =>
        {
            var form = await request.ReadFormAsync();
            var file = form.Files.FirstOrDefault();
            if (file is null) return ApiResults.Error("Файл не передан. Выберите файл .xlsx или .csv.");
            var commit = bool.TryParse(request.Query["commit"], out var q) ? q
                : bool.TryParse(form["commit"], out var f) && f;
            return Results.Ok(await import.ImportAsync(file, commit));
        }).WithSummary("Импорт ТА из .xlsx / .csv (commit=true - загрузить после проверки)")
            .DisableAntiforgery();
    }

    private static string Esc(string? s) => (s ?? "").Replace(';', ',').Replace('\n', ' ').Replace('\r', ' ');

    private static IQueryable<MachineDetailView> Filter(IQueryable<MachineDetailView> q, string? search, int? companyId, int? statusId)
    {
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.ToLower();
            q = q.Where(m => m.Name.ToLower().Contains(s) || m.LocationAddress.ToLower().Contains(s)
                || m.SerialNumber.ToLower().Contains(s) || m.InventoryNumber.ToLower().Contains(s) || m.ModelName.ToLower().Contains(s));
        }
        if (companyId is > 0) q = q.Where(m => m.CompanyId == companyId);
        if (statusId is > 0) q = q.Where(m => m.StatusId == statusId);
        return q;
    }

    private static void Apply(VendingMachine m, MachineEditDto dto)
    {
        m.Name = dto.Name.Trim();
        m.CompanyId = dto.CompanyId;
        m.ModelId = dto.ModelId;
        m.ModemId = dto.ModemId is > 0 ? dto.ModemId : null;
        m.StatusId = dto.StatusId;
        m.ConnectionTypeId = dto.ConnectionTypeId;
        m.LocationAddress = dto.LocationAddress.Trim();
        m.LocationPlace = dto.LocationPlace;
        m.SerialNumber = dto.SerialNumber.Trim();
        m.InventoryNumber = dto.InventoryNumber.Trim();
        m.ManufactureDate = dto.ManufactureDate.Date;
        m.CommissionedDate = dto.CommissionedDate.Date;
        m.LastVerificationDate = dto.LastVerificationDate?.Date;
        m.VerificationIntervalMonths = dto.VerificationIntervalMonths;
        m.ResourceHours = dto.ResourceHours;
        m.WorkedHours = dto.WorkedHours;
        m.NextServiceDate = dto.NextServiceDate?.Date;
        m.ServiceDurationHours = dto.ServiceDurationHours;
        m.InventoryDate = dto.InventoryDate?.Date;
        m.LastVerifiedBy = dto.LastVerifiedBy is > 0 ? dto.LastVerifiedBy : null;
        m.CashBalance = dto.CashBalance;
        m.Notes = dto.Notes;
    }

    private static async Task<string?> ValidateAsync(MachineEditDto dto, AppDbContext db, int? id)
    {
        if (string.IsNullOrWhiteSpace(dto.Name)) return "Укажите название автомата";
        if (string.IsNullOrWhiteSpace(dto.SerialNumber)) return "Укажите серийный номер";
        if (string.IsNullOrWhiteSpace(dto.InventoryNumber)) return "Укажите инвентарный номер";
        if (string.IsNullOrWhiteSpace(dto.LocationAddress)) return "Укажите адрес установки";
        if (dto.CompanyId <= 0 || !await db.Companies.AnyAsync(c => c.CompanyId == dto.CompanyId)) return "Выберите компанию (франчайзи)";
        if (dto.ModelId <= 0 || !await db.MachineModels.AnyAsync(m => m.ModelId == dto.ModelId)) return "Выберите модель аппарата";
        if (dto.StatusId <= 0 || !await db.MachineStatuses.AnyAsync(s => s.StatusId == dto.StatusId)) return "Выберите статус";
        if (dto.ServiceDurationHours is < 1 or > 20) return "Время обслуживания должно быть от 1 до 20 часов";
        if (dto.ResourceHours is <= 0) return "Ресурс ТА должен быть положительным числом";
        if (dto.WorkedHours < 0) return "Наработка не может быть отрицательной";
        if (dto.VerificationIntervalMonths is <= 0) return "Межповерочный интервал должен быть положительным числом";
        if (dto.VerificationIntervalMonths is not null && dto.LastVerificationDate is null)
            return "Для расчёта следующей поверки укажите дату последней поверки";
        if (id is not null && dto.CommissionedDate.Date > DateTime.UtcNow.Date && dto.CommissionedDate.Date > (await db.Machines.Where(x => x.MachineId == id).Select(x => x.CreatedDate).FirstAsync()))
            return "Дата ввода в эксплуатацию не может быть позже даты внесения ТА в систему";
        return null;
    }

    private static string HtmlExport(List<MachineDto> items)
    {
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang=\"ru\"><head><meta charset=\"utf-8\"><title>Торговые автоматы</title><style>");
        sb.Append("body{font-family:Segoe UI,Arial,sans-serif;margin:24px;color:#1f2937}h1{font-size:20px}");
        sb.Append("table{border-collapse:collapse;width:100%;font-size:13px}th{background:#2563eb;color:#fff;text-align:left;padding:8px}");
        sb.Append("td{padding:8px;border-bottom:1px solid #e5e7eb}tr:nth-child(even){background:#f3f4f6}.meta{color:#6b7280;margin-bottom:12px}</style></head><body>");
        sb.Append($"<h1>Торговые автоматы сети</h1><div class=\"meta\">Сформировано: {DateTime.Now:dd.MM.yyyy HH:mm}. Всего записей: {items.Count}</div>");
        sb.Append("<table><thead><tr><th>ID</th><th>Название</th><th>Модель</th><th>Компания</th><th>Модем</th><th>Адрес / место</th><th>В работе с</th><th>Статус</th></tr></thead><tbody>");
        foreach (var m in items)
            sb.Append($"<tr><td>{m.MachineId}</td><td>{System.Net.WebUtility.HtmlEncode(m.Name)}</td><td>{System.Net.WebUtility.HtmlEncode(m.ModelName)}</td><td>{System.Net.WebUtility.HtmlEncode(m.CompanyName)}</td><td>{m.ModemImei ?? "-1"}</td><td>{System.Net.WebUtility.HtmlEncode(m.LocationAddress + (string.IsNullOrWhiteSpace(m.LocationPlace) ? "" : ", " + m.LocationPlace))}</td><td>{m.CommissionedDate:dd.MM.yyyy}</td><td>{System.Net.WebUtility.HtmlEncode(m.StatusName)}</td></tr>");
        sb.Append("</tbody></table></body></html>");
        return sb.ToString();
    }
}
