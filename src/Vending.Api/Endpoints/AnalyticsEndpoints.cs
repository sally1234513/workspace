using Microsoft.EntityFrameworkCore;
using Vending.Api.Data;
using Vending.Api.Services;
using Vending.Shared;

namespace Vending.Api.Endpoints;

public static class AnalyticsEndpoints
{
    public static void MapAnalytics(this IEndpointRouteBuilder app)
    {
        // ------------------------------- Главная ------------------------------------
        app.MapGet("/api/dashboard", async (AppDbContext db) =>
        {
            var today = DateTime.UtcNow.Date;
            var week = today.AddDays(-6);
            var month = today.AddDays(-29);
            var machines = await db.MachineDetails.AsNoTracking().ToListAsync();
            var total = machines.Count;
            var working = machines.Count(m => m.StatusCode == "working");
            var broken = machines.Count(m => m.StatusCode == "broken");
            var service = machines.Count(m => m.StatusCode == "service");

            var salesToday = await db.Sales.AsNoTracking().Where(s => s.SaleAt >= today).SumAsync(s => (decimal?)s.Amount) ?? 0;
            var countToday = await db.Sales.AsNoTracking().CountAsync(s => s.SaleAt >= today);
            var salesWeek = await db.Sales.AsNoTracking().Where(s => s.SaleAt >= week).SumAsync(s => (decimal?)s.Amount) ?? 0;
            var salesMonth = await db.Sales.AsNoTracking().Where(s => s.SaleAt >= month).SumAsync(s => (decimal?)s.Amount) ?? 0;
            var collectedToday = await db.CashCollections.AsNoTracking().Where(c => c.CollectedAt >= today).SumAsync(c => (decimal?)c.Amount) ?? 0;
            var collectedWeek = await db.CashCollections.AsNoTracking().Where(c => c.CollectedAt >= week).SumAsync(c => (decimal?)c.Amount) ?? 0;
            var servicesWeek = await db.ServiceRecords.AsNoTracking().CountAsync(s => s.ServiceDate >= week);
            var ordersNew = await db.WorkOrders.AsNoTracking().CountAsync(o => o.StatusId == 1);

            var raw = await db.Sales.AsNoTracking().Where(s => s.SaleAt >= today.AddDays(-9))
                .GroupBy(s => s.SaleAt.Date).Select(g => new { Date = g.Key, Amount = g.Sum(x => x.Amount), Count = g.Count() })
                .ToDictionaryAsync(x => x.Date);
            var dynamics = Enumerable.Range(0, 10).Select(i =>
            {
                var d = today.AddDays(-9 + i);
                var r = raw.GetValueOrDefault(d);
                return new SalesPointDto(d, r?.Amount ?? 0, r?.Count ?? 0);
            }).ToList();

            var news = await db.News.AsNoTracking().Where(n => n.IsActive).OrderByDescending(n => n.PublishedAt).Take(6)
                .Select(n => new NewsDto(n.NewsId, n.Title, n.Body, n.PublishedAt)).ToListAsync();

            return Results.Ok(new DashboardDto(total, working, broken, service,
                total == 0 ? 0 : Math.Round(working * 100m / total, 1),
                salesToday, countToday, salesWeek, salesMonth, collectedToday, collectedWeek,
                machines.Sum(m => m.CashBalance), servicesWeek, ordersNew, dynamics, news));
        }).WithTags("Главная").RequireAuthorization().WithSummary("Сводка для главной страницы");

        // ------------------------------- Детальные отчёты ---------------------------
        app.MapGet("/api/reports", async (AppDbContext db, DateTime? from, DateTime? to, int? companyId) =>
        {
            var f = DateTime.SpecifyKind((from ?? DateTime.UtcNow.Date.AddDays(-29)).Date, DateTimeKind.Utc);
            var t = DateTime.SpecifyKind((to ?? DateTime.UtcNow.Date).Date.AddDays(1), DateTimeKind.Utc);
            var q = db.Sales.AsNoTracking().Where(s => s.SaleAt >= f && s.SaleAt < t);
            var machines = await db.MachineDetails.AsNoTracking().ToListAsync();
            if (companyId is > 0)
            {
                machines = machines.Where(m => m.CompanyId == companyId).ToList();
                var ids = machines.Select(m => m.MachineId).ToList();
                q = q.Where(s => ids.Contains(s.MachineId));
            }
            var sales = await q.ToListAsync();
            var total = sales.Sum(s => s.Amount);
            var byMachine = sales.GroupBy(s => s.MachineId)
                .Select(g => new MachineSalesReportDto(g.Key, machines.FirstOrDefault(m => m.MachineId == g.Key)?.Name ?? "", machines.FirstOrDefault(m => m.MachineId == g.Key)?.CompanyName ?? "", g.Sum(x => x.Amount), g.Count(), total == 0 ? 0 : Math.Round(g.Sum(x => x.Amount) * 100m / total, 1)))
                .OrderByDescending(x => x.Amount).ToList();
            var products = await db.Products.AsNoTracking().ToDictionaryAsync(p => p.ProductId, p => new { p.Name, p.Category });
            var days = Math.Max(1, (t - f).Days);
            var topProducts = sales.GroupBy(s => s.ProductId)
                .Select(g => new ProductReportDto(g.Key, products.GetValueOrDefault(g.Key)?.Name ?? "", products.GetValueOrDefault(g.Key)?.Category ?? "", g.Sum(x => x.Amount), g.Sum(x => x.Quantity), Math.Round((decimal)g.Sum(x => x.Quantity) / days, 2)))
                .OrderByDescending(x => x.Amount).ToList();
            var peak = sales.GroupBy(s => s.SaleAt.Hour)
                .Select(g => new PeakHourDto(g.Key, g.Sum(x => x.Amount), g.Count())).OrderBy(x => x.Hour).ToList();
            var pms = await db.PaymentMethods.AsNoTracking().ToDictionaryAsync(p => p.PaymentMethodId, p => p.Name);
            var byPayment = sales.GroupBy(s => s.PaymentMethodId)
                .Select(g => new PaymentReportDto(pms.GetValueOrDefault(g.Key, ""), g.Sum(x => x.Amount), g.Count())).OrderByDescending(x => x.Amount).ToList();
            var srv = await db.ServiceRecords.AsNoTracking().Where(s => s.ServiceDate >= f && s.ServiceDate < t).OrderByDescending(s => s.ServiceDate).Take(50).ToListAsync();
            var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => $"{u.LastName} {u.FirstName.FirstOrDefault()}.");
            var services = srv.Select(s => Map.Service(s, machines.FirstOrDefault(m => m.MachineId == s.MachineId)?.Name ?? "", users.GetValueOrDefault(s.PerformerId, ""))).ToList();

            return Results.Ok(new ReportsDto(f, t.AddDays(-1), total, sales.Count,
                sales.Count == 0 ? 0 : Math.Round(total / sales.Count, 2), byMachine, topProducts, peak, byPayment, services));
        }).WithTags("Отчёты").RequireAuthorization().WithSummary("Детальные отчёты");

        // ------------------------------- Монитор ТА ---------------------------------
        var monitor = app.MapGroup("/api/monitor").WithTags("Монитор ТА").RequireAuthorization();
        monitor.MapGet("/machines", async (AppDbContext db, MonitorEmulator emulator, string? state, string? connectionTypeId, string? extraStatus) =>
        {
            var q = db.MachineDetails.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(state)) q = q.Where(m => m.StatusCode == state);
            if (ApiResults.ParseId(connectionTypeId) is > 0 and var connId) q = q.Where(m => m.ConnectionTypeId == connId);
            var machines = await q.OrderBy(m => m.MachineId).ToListAsync();
            var items = await emulator.BuildAsync(machines, DateTime.UtcNow);
            if (!string.IsNullOrWhiteSpace(extraStatus))
                items = items.Where(i => i.Telemetry.Statuses.Contains(extraStatus)).ToList();
            return Results.Ok(new MonitorResponse(items, items.Count, items.Sum(i => i.CashBalance), MonitorEmulator.ExtraStatuses));
        }).WithSummary("Состояние всех ТА (с эмуляцией телеметрии)");
        monitor.MapGet("/machines/{id:int}", async (int id, AppDbContext db, MonitorEmulator emulator) =>
        {
            var m = await db.MachineDetails.AsNoTracking().FirstOrDefaultAsync(x => x.MachineId == id);
            if (m is null) return ApiResults.Error("ТА не найден", 404);
            var items = await emulator.BuildAsync([m], DateTime.UtcNow);
            return Results.Ok(items[0]);
        }).WithSummary("Состояние одного ТА");
        monitor.MapGet("/statuses", () => Results.Ok(MonitorEmulator.ExtraStatuses)).WithSummary("Справочник дополнительных статусов");
    }
}
