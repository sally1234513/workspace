using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Vending.Api.Data;
using Vending.Shared;

namespace Vending.Api.Services;

// =====================================================================================
//  Эмулятор телеметрии ТА: состояние связи, загрузка, денежные средства, статусы.
//  Значения детерминированы (аппарат + минутный интервал), поэтому «живут» во времени.
// =====================================================================================
public class MonitorEmulator(AppDbContext db)
{
    public static readonly IReadOnlyList<LookupItem> ExtraStatuses =
    [
        new(1, "Штатный режим", "OK"),
        new(2, "Нет связи", "NO_CONNECTION"),
        new(3, "Нет сдачи", "NO_CHANGE"),
        new(4, "Замятие товара", "JAM"),
        new(5, "Перегрев", "OVERHEAT"),
        new(6, "Низкий запас товара", "LOW_STOCK"),
        new(7, "Требуется обслуживание", "SERVICE_SOON"),
        new(8, "Ошибка терминала оплаты", "PAYMENT_ERROR"),
    ];

    public static string StatusName(string code) => ExtraStatuses.FirstOrDefault(s => s.Extra == code)?.Name ?? code;

    private static int Hash(int machineId, long bucket, int salt)
    {
        unchecked
        {
            int h = 17;
            h = h * 31 + machineId;
            h = h * 31 + (int)(bucket % 100000);
            h = h * 31 + salt;
            h ^= h >> 15; h *= 0x2c1b3c6d; h ^= h >> 12;
            return Math.Abs(h);
        }
    }

    public async Task<List<MonitorMachineDto>> BuildAsync(List<MachineDetailView> machines, DateTime now)
    {
        if (machines.Count == 0) return [];
        var ids = machines.Select(m => m.MachineId).ToList();
        var categories = await db.MachineModels.AsNoTracking().ToDictionaryAsync(m => m.ModelId, m => m.Category);
        var events = await db.Events.AsNoTracking().Where(e => ids.Contains(e.MachineId) && !e.IsResolved)
            .OrderByDescending(e => e.CreatedAt).ToListAsync();
        var inventory = await db.InventoryStatus.AsNoTracking().Where(i => ids.Contains(i.MachineId)).ToListAsync();
        var equipment = await db.MachineEquipment.AsNoTracking().Where(e => ids.Contains(e.MachineId))
            .Join(db.EquipmentTypes.AsNoTracking(), e => e.EquipmentTypeId, t => t.EquipmentTypeId,
                (e, t) => new { e.MachineId, Dto = new EquipmentDto(t.EquipmentTypeId, t.Name, e.SerialNumber, e.IsOk) })
            .ToListAsync();
        var lastSnap = await db.Telemetry.AsNoTracking().Where(t => ids.Contains(t.MachineId))
            .GroupBy(t => t.MachineId).Select(g => new { MachineId = g.Key, At = g.Max(x => x.CapturedAt) })
            .ToDictionaryAsync(x => x.MachineId, x => x.At);

        var bucket = (long)(now - DateTime.UnixEpoch).TotalMinutes;
        var result = new List<MonitorMachineDto>(machines.Count);
        var toSave = new List<MachineTelemetry>();

        foreach (var m in machines)
        {
            var isCoffee = categories.GetValueOrDefault(m.ModelId) == "Кофе";
            var mEvents = events.Where(e => e.MachineId == m.MachineId).Take(5).ToList();
            var mInv = inventory.Where(i => i.MachineId == m.MachineId).ToList();
            var lowStock = mInv.Any(i => i.NeedsRestock);

            // Состояние связи
            var noConnection = m.ConnectionTypeName == "Нет подключения";
            var online = !noConnection && m.StatusCode != "broken" && Hash(m.MachineId, bucket, 1) % 23 != 0;
            int? signal = !online ? null
                : m.ConnectionTypeName == "GSM-модем" ? 35 + Hash(m.MachineId, bucket, 2) % 65
                : 100;

            // Денежные средства в аппарате
            var cash = online ? Math.Round(m.CashBalance * (0.5m + Hash(m.MachineId, bucket, 3) % 50 / 100m), 2) : 0m;

            // Загрузка
            var loading = new Dictionary<string, int>();
            if (isCoffee)
            {
                loading["Кофе"] = 15 + Hash(m.MachineId, bucket, 4) % 80;
                loading["Сахар"] = 10 + Hash(m.MachineId, bucket, 5) % 85;
                loading["Молоко"] = 5 + Hash(m.MachineId, bucket, 6) % 90;
                loading["Стаканы"] = 10 + Hash(m.MachineId, bucket, 7) % 85;
                loading["Крышки"] = 25 + Hash(m.MachineId, bucket, 8) % 70;
                loading["Вода"] = 20 + Hash(m.MachineId, bucket, 9) % 75;
            }
            else
            {
                foreach (var g in mInv.GroupBy(i => i.ProductName.Contains("л") || i.ProductName.Contains("Кола") || i.ProductName.Contains("Вода") || i.ProductName.Contains("Энергетик") ? "Напитки" : "Снеки"))
                    loading[g.Key] = Math.Min(100, (int)Math.Round(g.Sum(x => x.Quantity) * 100.0 / (g.Count() * 30.0)));
                if (loading.Count == 0) loading["Товар"] = 0;
            }

            // Дополнительные статусы
            var statuses = new List<string>();
            if (!online) statuses.Add("NO_CONNECTION");
            foreach (var code in mEvents.Where(e => e.Level == "critical").Select(e => e.Code).Distinct())
                if (ExtraStatuses.Any(s => s.Extra == code)) statuses.Add(code);
            if (m.StatusCode == "broken" && !statuses.Any(s => s is "JAM" or "OVERHEAT" or "NO_CHANGE")) statuses.Add("PAYMENT_ERROR");
            if (lowStock) statuses.Add("LOW_STOCK");
            if (m.VerificationOverdue || (m.NextServiceDate is { } ns && ns <= now.Date.AddDays(5))) statuses.Add("SERVICE_SOON");
            if (online && m.StatusCode == "working")
            {
                if (Hash(m.MachineId, bucket, 10) % 17 == 0 && m.SupportsCash) statuses.Add("NO_CHANGE");
                if (Hash(m.MachineId, bucket, 11) % 29 == 0) statuses.Add("PAYMENT_ERROR");
            }
            if (statuses.Count == 0) statuses.Add("OK");

            var telemetry = new TelemetryDto(online, signal, cash, loading, statuses, now);
            result.Add(new MonitorMachineDto(
                m.MachineId, m.Name, string.IsNullOrWhiteSpace(m.LocationPlace) ? m.LocationAddress : m.LocationPlace,
                m.ModelName, m.CompanyName, m.StatusCode, m.StatusName, m.StatusColor, m.ConnectionTypeId,
                m.ConnectionTypeName, m.ProviderName, m.CashBalance, telemetry,
                mEvents.Select(e => Map.Event(e, m.Name)).ToList(),
                equipment.Where(e => e.MachineId == m.MachineId).Select(e => e.Dto).ToList(),
                m.Notes));

            // Снимок телеметрии сохраняется не чаще одного раза в 5 минут
            if (!lastSnap.TryGetValue(m.MachineId, out var at) || (now - at).TotalMinutes >= 5)
                toSave.Add(new MachineTelemetry
                {
                    MachineId = m.MachineId,
                    CapturedAt = now,
                    IsOnline = online,
                    SignalLevel = signal,
                    CashAmount = cash,
                    Loading = JsonSerializer.Serialize(loading),
                    Statuses = JsonSerializer.Serialize(statuses)
                });
        }

        if (toSave.Count > 0)
        {
            db.Telemetry.AddRange(toSave);
            await db.SaveChangesAsync();
        }
        return result;
    }
}
