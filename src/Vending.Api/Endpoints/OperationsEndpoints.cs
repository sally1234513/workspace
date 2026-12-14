using Microsoft.EntityFrameworkCore;
using Npgsql;
using Vending.Api.Data;
using Vending.Api.Services;
using Vending.Shared;

namespace Vending.Api.Endpoints;

public static class OperationsEndpoints
{
    public static void MapOperations(this IEndpointRouteBuilder app)
    {
        // ------------------------------- Товары -------------------------------------
        var products = app.MapGroup("/api/products").WithTags("Товары").RequireAuthorization();
        products.MapGet("/", async (AppDbContext db) =>
        {
            var list = await db.ProductPropensity.AsNoTracking().OrderBy(p => p.Name).ToListAsync();
            var active = await db.Products.AsNoTracking().ToDictionaryAsync(p => p.ProductId, p => new { p.Description, p.IsActive });
            return Results.Ok(list.Select(p => new ProductDto(p.ProductId, p.Name, active.GetValueOrDefault(p.ProductId)?.Description,
                p.Price, p.Category, active.GetValueOrDefault(p.ProductId)?.IsActive ?? true, p.SoldLast30Days,
                p.RevenueLast30Days, p.AvgDailySales, p.SalesPropensity)).ToList());
        }).WithSummary("Товары и склонность к продажам");
        products.MapPost("/", async (ProductEditDto dto, AppDbContext db) =>
        {
            if (string.IsNullOrWhiteSpace(dto.Name)) return ApiResults.Error("Укажите название товара");
            if (dto.Price <= 0) return ApiResults.Error("Цена должна быть больше нуля");
            var p = new Product { Name = dto.Name.Trim(), Description = dto.Description, Price = dto.Price, Category = dto.Category, IsActive = dto.IsActive };
            db.Products.Add(p);
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            return Results.Json(p, statusCode: 201);
        }).WithSummary("Добавить товар");
        products.MapPut("/{id:int}", async (int id, ProductEditDto dto, AppDbContext db) =>
        {
            var p = await db.Products.FindAsync(id);
            if (p is null) return ApiResults.Error("Товар не найден", 404);
            p.Name = dto.Name.Trim(); p.Description = dto.Description; p.Price = dto.Price; p.Category = dto.Category; p.IsActive = dto.IsActive;
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            return Results.Ok(p);
        }).WithSummary("Редактировать товар");
        products.MapDelete("/{id:int}", async (int id, AppDbContext db) =>
        {
            var p = await db.Products.FindAsync(id);
            if (p is null) return ApiResults.Error("Товар не найден", 404);
            p.IsActive = false;
            await db.SaveChangesAsync();
            return Results.Ok(new { message = "Товар деактивирован" });
        }).WithSummary("Деактивировать товар");

        // ------------------------------- Запасы в аппаратах -------------------------
        var inventory = app.MapGroup("/api/inventory").WithTags("Запасы").RequireAuthorization();
        inventory.MapGet("/", async (AppDbContext db, string? machineId) =>
        {
            var q = db.InventoryStatus.AsNoTracking().AsQueryable();
            if (ApiResults.ParseId(machineId) is > 0 and var mid) q = q.Where(i => i.MachineId == mid);
            return Results.Ok((await q.OrderBy(i => i.MachineId).ThenBy(i => i.SlotCode).ToListAsync()).Select(Map.Inventory).ToList());
        }).WithSummary("Остатки товаров в аппаратах");
        inventory.MapPost("/", async (InventoryEditDto dto, AppDbContext db) =>
        {
            if (dto.Quantity < 0 || dto.MinQuantity < 0) return ApiResults.Error("Количество не может быть отрицательным");
            var item = await db.Inventory.FindAsync(dto.MachineId, dto.ProductId);
            if (item is null)
            {
                item = new MachineInventory { MachineId = dto.MachineId, ProductId = dto.ProductId };
                db.Inventory.Add(item);
            }
            item.SlotCode = dto.SlotCode; item.Quantity = dto.Quantity; item.MinQuantity = dto.MinQuantity;
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            return Results.Ok(item);
        }).WithSummary("Установить остаток товара в аппарате");

        // ------------------------------- Продажи ------------------------------------
        var sales = app.MapGroup("/api/sales").WithTags("Продажи").RequireAuthorization();
        sales.MapGet("/", async (AppDbContext db, string? machineId, DateTime? from, DateTime? to, string? page, string? pageSize) =>
        {
            var q = db.Sales.AsNoTracking().AsQueryable();
            if (ApiResults.ParseId(machineId) is > 0 and var mid) q = q.Where(s => s.MachineId == mid);
            if (from is not null) q = q.Where(s => s.SaleAt >= from.Value.ToUtc());
            if (to is not null) q = q.Where(s => s.SaleAt <= to.Value.ToUtc());
            var total = await q.CountAsync();
            var p = Math.Max(1, ApiResults.ParseId(page) ?? 1);
            var ps = Math.Clamp(ApiResults.ParseId(pageSize) ?? 50, 1, 500);
            var list = await q.OrderByDescending(s => s.SaleAt).Skip((p - 1) * ps).Take(ps).ToListAsync();
            var machines = await db.MachineDetails.AsNoTracking().ToDictionaryAsync(m => m.MachineId, m => m.Name);
            var prods = await db.Products.AsNoTracking().ToDictionaryAsync(x => x.ProductId, x => x.Name);
            var pms = await db.PaymentMethods.AsNoTracking().ToDictionaryAsync(x => x.PaymentMethodId, x => x.Name);
            return Results.Ok(new PagedResult<SaleDto>(list.Select(s => new SaleDto(s.SaleId, s.MachineId,
                machines.GetValueOrDefault(s.MachineId, ""), s.ProductId, prods.GetValueOrDefault(s.ProductId, ""),
                s.Quantity, s.UnitPrice, s.Amount, s.SaleAt, pms.GetValueOrDefault(s.PaymentMethodId, ""))).ToList(), total, p, ps));
        }).WithSummary("Журнал продаж");
        sales.MapPost("/", async (SaleCreateDto dto, AppDbContext db) =>
        {
            if (dto.Quantity <= 0) return ApiResults.Error("Количество должно быть больше нуля");
            var product = await db.Products.FindAsync(dto.ProductId);
            if (product is null) return ApiResults.Error("Товар не найден", 404);
            var stock = await db.Inventory.FindAsync(dto.MachineId, dto.ProductId);
            if (stock is null || stock.Quantity < dto.Quantity) return ApiResults.Error("Недостаточно товара в аппарате");
            var sale = new Sale
            {
                MachineId = dto.MachineId, ProductId = dto.ProductId, Quantity = dto.Quantity, UnitPrice = product.Price,
                Amount = product.Price * dto.Quantity, SaleAt = (dto.SaleAt ?? DateTime.UtcNow).ToUtc(), PaymentMethodId = dto.PaymentMethodId
            };
            db.Sales.Add(sale);
            stock.Quantity -= dto.Quantity;
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            return Results.Json(sale, statusCode: 201);
        }).WithSummary("Зарегистрировать продажу");

        // ------------------------------- Обслуживание -------------------------------
        var service = app.MapGroup("/api/service-records").WithTags("Обслуживание").RequireAuthorization();
        service.MapGet("/", async (AppDbContext db, string? machineId) =>
        {
            var q = db.ServiceRecords.AsNoTracking().AsQueryable();
            if (ApiResults.ParseId(machineId) is > 0 and var mid) q = q.Where(s => s.MachineId == mid);
            var list = await q.OrderByDescending(s => s.ServiceDate).Take(200).ToListAsync();
            var machines = await db.MachineDetails.AsNoTracking().ToDictionaryAsync(m => m.MachineId, m => m.Name);
            var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => $"{u.LastName} {u.FirstName.FirstOrDefault()}.");
            return Results.Ok(list.Select(s => Map.Service(s, machines.GetValueOrDefault(s.MachineId, ""), users.GetValueOrDefault(s.PerformerId, ""))).ToList());
        }).WithSummary("Журнал обслуживания");
        service.MapPost("/", async (ServiceRecordCreateDto dto, AppDbContext db) =>
        {
            if (string.IsNullOrWhiteSpace(dto.WorkDescription)) return ApiResults.Error("Опишите выполненные работы");
            var s = new ServiceRecord { MachineId = dto.MachineId, ServiceDate = dto.ServiceDate.Date, WorkDescription = dto.WorkDescription, Problems = dto.Problems, PerformerId = dto.PerformerId, CreatedAt = DateTime.UtcNow };
            db.ServiceRecords.Add(s);
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            return Results.Json(s, statusCode: 201);
        }).WithSummary("Добавить запись об обслуживании");

        // ------------------------------- События ------------------------------------
        var events = app.MapGroup("/api/events").WithTags("События").RequireAuthorization();
        events.MapGet("/", async (AppDbContext db, string? machineId, string? level, bool? unresolvedOnly) =>
        {
            var q = db.Events.AsNoTracking().AsQueryable();
            if (ApiResults.ParseId(machineId) is > 0 and var mid) q = q.Where(e => e.MachineId == mid);
            if (!string.IsNullOrWhiteSpace(level)) q = q.Where(e => e.Level == level);
            if (unresolvedOnly == true) q = q.Where(e => !e.IsResolved);
            var list = await q.OrderByDescending(e => e.CreatedAt).Take(200).ToListAsync();
            var machines = await db.MachineDetails.AsNoTracking().ToDictionaryAsync(m => m.MachineId, m => m.Name);
            return Results.Ok(list.Select(e => Map.Event(e, machines.GetValueOrDefault(e.MachineId, ""))).ToList());
        }).WithSummary("Журнал событий ТА");

        // ------------------------------- Push-уведомления ---------------------------
        var notifications = app.MapGroup("/api/notifications").WithTags("Уведомления").RequireAuthorization();
        notifications.MapGet("/", async (AppDbContext db, bool? unreadOnly) =>
        {
            var q = db.Notifications.AsNoTracking().AsQueryable();
            if (unreadOnly == true) q = q.Where(n => !n.IsRead);
            var list = await q.OrderByDescending(n => n.CreatedAt).Take(100).ToListAsync();
            var machines = await db.MachineDetails.AsNoTracking().ToDictionaryAsync(m => m.MachineId, m => m.Name);
            return Results.Ok(list.Select(n => Map.Notification(n, n.MachineId is null ? null : machines.GetValueOrDefault(n.MachineId.Value))).ToList());
        }).WithSummary("Журнал push-уведомлений");
        notifications.MapPost("/", async (NotificationCreateDto dto, AppDbContext db, HttpContext ctx) =>
        {
            if (dto.Level is not ("critical" or "warning" or "info")) return ApiResults.Error("Уровень должен быть critical, warning или info");
            var n = new Notification { MachineId = dto.MachineId, UserId = ctx.UserId(), Level = dto.Level, Title = dto.Title, Message = dto.Message, Source = "desktop", CreatedAt = DateTime.UtcNow };
            db.Notifications.Add(n);
            await db.SaveChangesAsync();
            return Results.Json(Map.Notification(n, null), statusCode: 201);
        }).WithSummary("Отправить уведомление на сервер");
        notifications.MapPatch("/{id:long}/read", async (long id, AppDbContext db) =>
        {
            var n = await db.Notifications.FindAsync(id);
            if (n is null) return ApiResults.Error("Уведомление не найдено", 404);
            n.IsRead = true;
            await db.SaveChangesAsync();
            return Results.Ok(new { message = "Прочитано" });
        }).WithSummary("Отметить уведомление прочитанным");
        notifications.MapPost("/read-all", async (AppDbContext db) =>
        {
            await db.Notifications.Where(n => !n.IsRead).ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));
            return Results.Ok(new { message = "Все уведомления прочитаны" });
        }).WithSummary("Отметить все прочитанными");

        // ------------------------------- ТМЦ ----------------------------------------
        var tmc = app.MapGroup("/api/tmc").WithTags("Учёт ТМЦ").RequireAuthorization();
        tmc.MapGet("/categories", async (AppDbContext db) =>
            Results.Ok(await db.TmcCategories.AsNoTracking().OrderBy(c => c.Name).Select(c => new LookupItem(c.CategoryId, c.Name, "")).ToListAsync()))
            .WithSummary("Категории ТМЦ");
        tmc.MapGet("/items", async (AppDbContext db) =>
        {
            var cats = await db.TmcCategories.AsNoTracking().ToDictionaryAsync(c => c.CategoryId, c => c.Name);
            var list = await db.TmcItems.AsNoTracking().OrderBy(i => i.CategoryId).ThenBy(i => i.Name).ToListAsync();
            return Results.Ok(list.Select(i => new TmcItemDto(i.ItemId, i.CategoryId, cats.GetValueOrDefault(i.CategoryId, ""), i.Name, i.Unit,
                i.Quantity, i.MinQuantity, i.Price, i.Quantity <= i.MinQuantity)).ToList());
        }).WithSummary("Остатки ТМЦ");
        tmc.MapPost("/items", async (TmcItemEditDto dto, AppDbContext db) =>
        {
            if (string.IsNullOrWhiteSpace(dto.Name)) return ApiResults.Error("Укажите наименование ТМЦ");
            var i = new TmcItem { CategoryId = dto.CategoryId, Name = dto.Name.Trim(), Unit = dto.Unit, MinQuantity = dto.MinQuantity, Price = dto.Price, Quantity = 0 };
            db.TmcItems.Add(i);
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            return Results.Json(i, statusCode: 201);
        }).WithSummary("Добавить ТМЦ");
        tmc.MapPut("/items/{id:int}", async (int id, TmcItemEditDto dto, AppDbContext db) =>
        {
            var i = await db.TmcItems.FindAsync(id);
            if (i is null) return ApiResults.Error("ТМЦ не найдено", 404);
            i.CategoryId = dto.CategoryId; i.Name = dto.Name.Trim(); i.Unit = dto.Unit; i.MinQuantity = dto.MinQuantity; i.Price = dto.Price;
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            return Results.Ok(i);
        }).WithSummary("Редактировать ТМЦ");
        tmc.MapGet("/movements", async (AppDbContext db, string? itemId) =>
        {
            var q = db.TmcMovements.AsNoTracking().AsQueryable();
            if (ApiResults.ParseId(itemId) is > 0 and var iid) q = q.Where(m => m.ItemId == iid);
            var list = await q.OrderByDescending(m => m.MovedAt).Take(200).ToListAsync();
            var items = await db.TmcItems.AsNoTracking().ToDictionaryAsync(i => i.ItemId, i => i.Name);
            var machines = await db.MachineDetails.AsNoTracking().ToDictionaryAsync(m => m.MachineId, m => m.Name);
            var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => $"{u.LastName} {u.FirstName.FirstOrDefault()}.");
            return Results.Ok(list.Select(m => new TmcMovementDto(m.MovementId, m.ItemId, items.GetValueOrDefault(m.ItemId, ""),
                m.MachineId, m.MachineId is null ? null : machines.GetValueOrDefault(m.MachineId.Value), m.MovementType, m.Quantity, m.MovedAt,
                m.UserId is null ? null : users.GetValueOrDefault(m.UserId.Value), m.Comment)).ToList());
        }).WithSummary("Журнал движения ТМЦ");
        tmc.MapPost("/movements", async (TmcMovementCreateDto dto, AppDbContext db, HttpContext ctx) =>
        {
            if (dto.Quantity <= 0) return ApiResults.Error("Количество должно быть больше нуля");
            if (dto.MovementType is not ("in" or "out" or "writeoff")) return ApiResults.Error("Тип движения: in, out или writeoff");
            var m = new TmcMovement { ItemId = dto.ItemId, MachineId = dto.MachineId is > 0 ? dto.MachineId : null, MovementType = dto.MovementType, Quantity = dto.Quantity, MovedAt = DateTime.UtcNow, UserId = ctx.UserId(), Comment = dto.Comment };
            db.TmcMovements.Add(m);
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            return Results.Json(m, statusCode: 201);
        }).WithSummary("Зарегистрировать движение ТМЦ");
    }
}
