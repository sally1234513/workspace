using Microsoft.EntityFrameworkCore;
using Npgsql;
using Vending.Api.Data;
using Vending.Api.Services;
using Vending.Shared;

namespace Vending.Api.Endpoints;

public static class AdminEndpoints
{
    public static void MapAdmin(this IEndpointRouteBuilder app)
    {
        // ------------------------------- Компании -----------------------------------
        var companies = app.MapGroup("/api/companies").WithTags("Компании").RequireAuthorization();
        companies.MapGet("/", async (AppDbContext db) =>
        {
            var counts = await db.Machines.AsNoTracking().Where(m => !m.IsDeleted).GroupBy(m => m.CompanyId)
                .Select(g => new { CompanyId = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.CompanyId, x => x.Count);
            var list = await db.Companies.AsNoTracking().OrderBy(c => c.CompanyId).ToListAsync();
            return Results.Ok(list.Select(c => Map.Company(c, counts.GetValueOrDefault(c.CompanyId))).ToList());
        }).WithSummary("Список компаний");
        companies.MapPost("/", async (CompanyEditDto dto, AppDbContext db) =>
        {
            if (string.IsNullOrWhiteSpace(dto.Name)) return ApiResults.Error("Укажите название компании");
            var c = new Company { Name = dto.Name.Trim(), Kind = dto.Kind, Inn = dto.Inn, Address = dto.Address, Phone = dto.Phone, Email = dto.Email, IsActive = dto.IsActive, CreatedAt = DateTime.UtcNow };
            db.Companies.Add(c);
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            return Results.Json(Map.Company(c, 0), statusCode: 201);
        }).WithSummary("Добавить компанию");
        companies.MapPut("/{id:int}", async (int id, CompanyEditDto dto, AppDbContext db) =>
        {
            var c = await db.Companies.FindAsync(id);
            if (c is null) return ApiResults.Error("Компания не найдена", 404);
            c.Name = dto.Name.Trim(); c.Kind = dto.Kind; c.Inn = dto.Inn; c.Address = dto.Address; c.Phone = dto.Phone; c.Email = dto.Email; c.IsActive = dto.IsActive;
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            return Results.Ok(Map.Company(c, await db.Machines.CountAsync(m => m.CompanyId == id && !m.IsDeleted)));
        }).WithSummary("Редактировать компанию");
        companies.MapDelete("/{id:int}", async (int id, AppDbContext db) =>
        {
            if (await db.Machines.AnyAsync(m => m.CompanyId == id && !m.IsDeleted)) return ApiResults.Error("Нельзя удалить компанию, у которой есть торговые автоматы");
            var c = await db.Companies.FindAsync(id);
            if (c is null) return ApiResults.Error("Компания не найдена", 404);
            db.Companies.Remove(c);
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            return Results.Ok(new { message = "Компания удалена" });
        }).WithSummary("Удалить компанию");

        // ------------------------------- Пользователи -------------------------------
        var users = app.MapGroup("/api/users").WithTags("Пользователи").RequireAuthorization();
        users.MapGet("/", async (AppDbContext db, string? role) =>
        {
            var q = db.Users.AsNoTracking().Include(u => u.Role).Include(u => u.Company).Include(u => u.Skills).AsQueryable();
            if (!string.IsNullOrWhiteSpace(role)) q = q.Where(u => u.Role!.Code == role);
            var list = await q.OrderBy(u => u.UserId).ToListAsync();
            return Results.Ok(list.Select(Map.User).ToList());
        }).WithSummary("Список пользователей");
        users.MapPost("/", async (UserEditDto dto, AppDbContext db) =>
        {
            if (string.IsNullOrWhiteSpace(dto.LastName) || string.IsNullOrWhiteSpace(dto.FirstName)) return ApiResults.Error("Укажите фамилию и имя");
            if (string.IsNullOrWhiteSpace(dto.Email)) return ApiResults.Error("Укажите email");
            if (string.IsNullOrWhiteSpace(dto.Password) || dto.Password.Length < 6) return ApiResults.Error("Пароль должен содержать не менее 6 символов");
            var u = new AppUser
            {
                CompanyId = dto.CompanyId, RoleId = dto.RoleId, LastName = dto.LastName.Trim(), FirstName = dto.FirstName.Trim(),
                MiddleName = dto.MiddleName, Email = dto.Email.Trim().ToLower(), Phone = dto.Phone, EmployeeNumber = dto.EmployeeNumber,
                PasswordHash = PasswordHasher.Hash(dto.Password), IsActive = dto.IsActive, CreatedAt = DateTime.UtcNow
            };
            db.Users.Add(u);
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            if (dto.ModelIds is { Length: > 0 })
            {
                db.EngineerSkills.AddRange(dto.ModelIds.Select(mid => new EngineerSkill { UserId = u.UserId, ModelId = mid }));
                await db.SaveChangesAsync();
            }
            var created = await db.Users.Include(x => x.Role).Include(x => x.Company).Include(x => x.Skills).FirstAsync(x => x.UserId == u.UserId);
            return Results.Json(Map.User(created), statusCode: 201);
        }).WithSummary("Добавить пользователя");
        users.MapPut("/{id:int}", async (int id, UserEditDto dto, AppDbContext db) =>
        {
            var u = await db.Users.Include(x => x.Skills).FirstOrDefaultAsync(x => x.UserId == id);
            if (u is null) return ApiResults.Error("Пользователь не найден", 404);
            u.CompanyId = dto.CompanyId; u.RoleId = dto.RoleId; u.LastName = dto.LastName.Trim(); u.FirstName = dto.FirstName.Trim();
            u.MiddleName = dto.MiddleName; u.Email = dto.Email.Trim().ToLower(); u.Phone = dto.Phone; u.EmployeeNumber = dto.EmployeeNumber; u.IsActive = dto.IsActive;
            if (!string.IsNullOrWhiteSpace(dto.Password))
            {
                if (dto.Password.Length < 6) return ApiResults.Error("Пароль должен содержать не менее 6 символов");
                u.PasswordHash = PasswordHasher.Hash(dto.Password);
            }
            db.EngineerSkills.RemoveRange(u.Skills);
            if (dto.ModelIds is { Length: > 0 })
                db.EngineerSkills.AddRange(dto.ModelIds.Select(mid => new EngineerSkill { UserId = u.UserId, ModelId = mid }));
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            var updated = await db.Users.Include(x => x.Role).Include(x => x.Company).Include(x => x.Skills).FirstAsync(x => x.UserId == id);
            return Results.Ok(Map.User(updated));
        }).WithSummary("Редактировать пользователя");
        users.MapDelete("/{id:int}", async (int id, AppDbContext db, HttpContext ctx) =>
        {
            if (ctx.UserId() == id) return ApiResults.Error("Нельзя удалить собственную учётную запись");
            var u = await db.Users.FindAsync(id);
            if (u is null) return ApiResults.Error("Пользователь не найден", 404);
            u.IsActive = false;
            await db.SaveChangesAsync();
            return Results.Ok(new { message = "Пользователь деактивирован" });
        }).WithSummary("Деактивировать пользователя");

        // ------------------------------- Провайдеры связи ---------------------------
        app.MapGet("/api/providers", async (AppDbContext db) =>
            Results.Ok(await db.Providers.AsNoTracking().OrderBy(p => p.Name).Select(p => new LookupItem(p.ProviderId, p.Name, null)).ToListAsync()))
            .WithTags("Модемы").RequireAuthorization().WithSummary("Справочник провайдеров связи");

        // ------------------------------- Модемы -------------------------------------
        var modems = app.MapGroup("/api/modems").WithTags("Модемы").RequireAuthorization();
        modems.MapGet("/", async (AppDbContext db) =>
        {
            var list = await db.Modems.AsNoTracking().Include(m => m.Provider).OrderBy(m => m.ModemId).ToListAsync();
            var bound = await db.Machines.AsNoTracking().Where(m => m.ModemId != null && !m.IsDeleted)
                .ToDictionaryAsync(m => m.ModemId!.Value, m => new { m.MachineId, m.Name });
            return Results.Ok(list.Select(m => bound.TryGetValue(m.ModemId, out var b)
                ? Map.Modem(m, b.MachineId, b.Name) : Map.Modem(m, null, null)).ToList());
        }).WithSummary("Список модемов");
        modems.MapPost("/", async (ModemEditDto dto, AppDbContext db) =>
        {
            var m = new Modem { Imei = dto.Imei.Trim(), Model = dto.Model.Trim(), ProviderId = dto.ProviderId, IsActive = dto.IsActive, InstalledAt = dto.InstalledAt.Date };
            db.Modems.Add(m);
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            return Results.Json(Map.Modem(m, null, null), statusCode: 201);
        }).WithSummary("Добавить модем");
        modems.MapPut("/{id:int}", async (int id, ModemEditDto dto, AppDbContext db) =>
        {
            var m = await db.Modems.FindAsync(id);
            if (m is null) return ApiResults.Error("Модем не найден", 404);
            m.Imei = dto.Imei.Trim(); m.Model = dto.Model.Trim(); m.ProviderId = dto.ProviderId; m.IsActive = dto.IsActive; m.InstalledAt = dto.InstalledAt.Date;
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            return Results.Ok(Map.Modem(m, null, null));
        }).WithSummary("Редактировать модем");
        modems.MapDelete("/{id:int}", async (int id, AppDbContext db) =>
        {
            if (await db.Machines.AnyAsync(m => m.ModemId == id && !m.IsDeleted)) return ApiResults.Error("Модем привязан к ТА. Сначала отвяжите его.");
            var m = await db.Modems.FindAsync(id);
            if (m is null) return ApiResults.Error("Модем не найден", 404);
            db.Modems.Remove(m);
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            return Results.Ok(new { message = "Модем удалён" });
        }).WithSummary("Удалить модем");

        // ------------------------------- Модели аппаратов ---------------------------
        var models = app.MapGroup("/api/models").WithTags("Модели аппаратов").RequireAuthorization();
        models.MapGet("/", async (AppDbContext db) =>
        {
            var list = await db.MachineModels.AsNoTracking().Include(m => m.Manufacturer).Include(m => m.Country).Include(m => m.MachineType)
                .OrderBy(m => m.Name).ToListAsync();
            return Results.Ok(list.Select(m => new
            {
                m.ModelId, m.Name, m.ManufacturerId, ManufacturerName = m.Manufacturer?.Name, m.CountryId, CountryName = m.Country?.Name,
                m.MachineTypeId, MachineTypeName = m.MachineType?.Name, m.Category,
                MachineCount = db.Machines.Count(x => x.ModelId == m.ModelId && !x.IsDeleted)
            }).ToList());
        }).WithSummary("Список моделей");
        models.MapPost("/", async (MachineModelDto dto, AppDbContext db) =>
        {
            if (string.IsNullOrWhiteSpace(dto.Name)) return ApiResults.Error("Укажите название модели");
            var m = new MachineModel { Name = dto.Name.Trim(), ManufacturerId = dto.ManufacturerId, CountryId = dto.CountryId, MachineTypeId = dto.MachineTypeId, Category = dto.Category };
            db.MachineModels.Add(m);
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            return Results.Json(m, statusCode: 201);
        }).WithSummary("Добавить модель");
        models.MapPut("/{id:int}", async (int id, MachineModelDto dto, AppDbContext db) =>
        {
            var m = await db.MachineModels.FindAsync(id);
            if (m is null) return ApiResults.Error("Модель не найдена", 404);
            m.Name = dto.Name.Trim(); m.ManufacturerId = dto.ManufacturerId; m.CountryId = dto.CountryId; m.MachineTypeId = dto.MachineTypeId; m.Category = dto.Category;
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            return Results.Ok(m);
        }).WithSummary("Редактировать модель");
        models.MapDelete("/{id:int}", async (int id, AppDbContext db) =>
        {
            if (await db.Machines.AnyAsync(m => m.ModelId == id && !m.IsDeleted)) return ApiResults.Error("Модель используется торговыми автоматами");
            var m = await db.MachineModels.FindAsync(id);
            if (m is null) return ApiResults.Error("Модель не найдена", 404);
            db.MachineModels.Remove(m);
            try { await db.SaveChangesAsync(); } catch (DbUpdateException ex) { return ApiResults.FromDb(ex); }
            return Results.Ok(new { message = "Модель удалена" });
        }).WithSummary("Удалить модель");

        // ------------------------------- Новости ------------------------------------
        var news = app.MapGroup("/api/news").WithTags("Новости").RequireAuthorization();
        news.MapGet("/", async (AppDbContext db) =>
            Results.Ok(await db.News.AsNoTracking().Where(n => n.IsActive).OrderByDescending(n => n.PublishedAt)
                .Select(n => new NewsDto(n.NewsId, n.Title, n.Body, n.PublishedAt)).ToListAsync())).WithSummary("Список новостей");
        news.MapPost("/", async (NewsEditDto dto, AppDbContext db, HttpContext ctx) =>
        {
            if (string.IsNullOrWhiteSpace(dto.Title)) return ApiResults.Error("Укажите заголовок новости");
            var n = new News { Title = dto.Title.Trim(), Body = dto.Body, PublishedAt = DateTime.UtcNow, IsActive = true, AuthorId = ctx.UserId() };
            db.News.Add(n);
            await db.SaveChangesAsync();
            return Results.Json(new NewsDto(n.NewsId, n.Title, n.Body, n.PublishedAt), statusCode: 201);
        }).WithSummary("Добавить новость");
        news.MapPut("/{id:int}", async (int id, NewsEditDto dto, AppDbContext db) =>
        {
            var n = await db.News.FindAsync(id);
            if (n is null) return ApiResults.Error("Новость не найдена", 404);
            n.Title = dto.Title.Trim(); n.Body = dto.Body;
            await db.SaveChangesAsync();
            return Results.Ok(new NewsDto(n.NewsId, n.Title, n.Body, n.PublishedAt));
        }).WithSummary("Редактировать новость");
        news.MapDelete("/{id:int}", async (int id, AppDbContext db) =>
        {
            var n = await db.News.FindAsync(id);
            if (n is null) return ApiResults.Error("Новость не найдена", 404);
            n.IsActive = false;
            await db.SaveChangesAsync();
            return Results.Ok(new { message = "Новость удалена" });
        }).WithSummary("Удалить новость");
    }
}

public record MachineModelDto(string Name, int ManufacturerId, int CountryId, int MachineTypeId, string Category);
