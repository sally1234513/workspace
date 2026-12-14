using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Vending.Desktop.Services;
using Vending.Shared;

namespace Vending.Desktop.ViewModels;

public record StatusChip(string Name, string Code)
{
    public string Color => Code switch
    {
        "OK" => "#16A34A",
        "LOW_STOCK" or "SERVICE_SOON" => "#F59E0B",
        _ => "#DC2626"
    };
}

public class MonitorRow
{
    public int Number { get; init; }
    public string Name { get; init; } = "";
    public string Place { get; init; } = "";
    public string Model { get; init; } = "";
    public string Company { get; init; } = "";
    public string StatusName { get; init; } = "";
    public string StatusColor { get; init; } = "#6B7280";
    public bool IsOnline { get; init; }
    public string SignalText { get; init; } = "";
    public string Provider { get; init; } = "";
    public string ConnectionType { get; init; } = "";
    public string LoadingText { get; init; } = "";
    public decimal CashAmount { get; init; }
    public decimal CashBalance { get; init; }
    public int EventCount { get; init; }
    public string LastEvent { get; init; } = "";
    public string LastEventLevel { get; init; } = "info";
    public IReadOnlyList<EquipmentDto> Equipment { get; init; } = [];
    public IReadOnlyList<StatusChip> Statuses { get; init; } = [];
    public string Extra { get; init; } = "";
}

// ------------------------------- Монитор ТА ----------------------------------------
public partial class MonitorViewModel(ApiClient api, NotificationService notifications) : ViewModelBase, ILoadable
{
    private readonly HashSet<string> _notified = [];
    private DispatcherTimer? _timer;

    public ObservableCollection<MonitorRow> Items { get; } = [];
    public ObservableCollection<LookupItem> States { get; } =
    [
        new(0, "Все состояния", ""),
        new(1, "Работает (зелёный)", "working"),
        new(2, "Не работает (красный)", "broken"),
        new(3, "На обслуживании (синий)", "service")
    ];
    public ObservableCollection<LookupItem> ConnectionTypes { get; } = [new(0, "Все типы подключения", "")];
    public ObservableCollection<LookupItem> ExtraStatuses { get; } = [new(0, "Все дополнительные статусы", "")];

    [ObservableProperty] private LookupItem? _selectedState;
    [ObservableProperty] private LookupItem? _selectedConnection;
    [ObservableProperty] private LookupItem? _selectedExtra;
    [ObservableProperty] private int _totalMachines;
    [ObservableProperty] private decimal _totalCash;
    [ObservableProperty] private string _updatedAt = "";

    public async Task LoadAsync()
    {
        if (ConnectionTypes.Count == 1)
        {
            var dict = await api.GetDictionariesAsync();
            foreach (var c in dict.ConnectionTypes) ConnectionTypes.Add(new LookupItem(c.Id, c.Name, c.Extra));
        }
        SelectedState ??= States[0];
        SelectedConnection ??= ConnectionTypes[0];
        SelectedExtra ??= ExtraStatuses[0];
        await ApplyAsync();
        _timer ??= CreateTimer();
    }

    private DispatcherTimer CreateTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
        timer.Tick += async (_, _) => await ApplyAsync();
        timer.Start();
        return timer;
    }

    [RelayCommand]
    private async Task ApplyAsync()
    {
        await RunAsync(this, async () =>
        {
            var resp = await api.GetMonitorAsync(SelectedState?.Extra, SelectedConnection?.Id, SelectedExtra?.Extra);
            Items.Clear();
            foreach (var m in resp.Items) Items.Add(ToRow(m));
            TotalMachines = resp.TotalMachines;
            TotalCash = resp.TotalCash;
            UpdatedAt = DateTime.Now.ToString("HH:mm:ss");
            if (ExtraStatuses.Count == 1)
                foreach (var s in resp.ExtraStatuses) ExtraStatuses.Add(new LookupItem(s.Id, s.Name, s.Extra));
            NotifyProblems(resp.Items);
        });
    }

    [RelayCommand]
    private async Task ResetAsync()
    {
        SelectedState = States[0];
        SelectedConnection = ConnectionTypes[0];
        SelectedExtra = ExtraStatuses[0];
        await ApplyAsync();
    }

    private static MonitorRow ToRow(MonitorMachineDto m) => new()
    {
        Number = m.MachineId,
        Name = m.Name,
        Place = m.Place,
        Model = m.ModelName,
        Company = m.CompanyName,
        StatusName = m.StatusName,
        StatusColor = m.StatusColor,
        IsOnline = m.Telemetry.IsOnline,
        SignalText = m.Telemetry.SignalLevel is { } s ? s + " %" : "—",
        Provider = m.ProviderName ?? "—",
        ConnectionType = m.ConnectionTypeName,
        LoadingText = string.Join(" · ", m.Telemetry.Loading.Select(kv => $"{kv.Key} {kv.Value}%")),
        CashAmount = m.Telemetry.CashAmount,
        CashBalance = m.CashBalance,
        EventCount = m.Events.Count,
        LastEvent = m.Events.FirstOrDefault()?.Message ?? "Событий нет",
        LastEventLevel = m.Events.FirstOrDefault()?.Level ?? "info",
        Equipment = m.Equipment,
        Statuses = m.Telemetry.Statuses.Select(c => new StatusChip(StatusName(c), c)).ToList(),
        Extra = string.IsNullOrWhiteSpace(m.Notes) ? m.CompanyName : m.Notes!
    };

    private static string StatusName(string code) => code switch
    {
        "OK" => "Штатный режим",
        "NO_CONNECTION" => "Нет связи",
        "NO_CHANGE" => "Нет сдачи",
        "JAM" => "Замятие товара",
        "OVERHEAT" => "Перегрев",
        "LOW_STOCK" => "Низкий запас",
        "SERVICE_SOON" => "Требуется ТО",
        "PAYMENT_ERROR" => "Ошибка оплаты",
        _ => code
    };

    // Push-уведомления по критическим и предупреждающим статусам (без повторов)
    private void NotifyProblems(IReadOnlyList<MonitorMachineDto> items)
    {
        var count = 0;
        foreach (var m in items)
        {
            foreach (var code in m.Telemetry.Statuses)
            {
                var level = code switch
                {
                    "NO_CONNECTION" or "NO_CHANGE" or "JAM" or "OVERHEAT" or "PAYMENT_ERROR" => "critical",
                    "LOW_STOCK" or "SERVICE_SOON" => "warning",
                    _ => null
                };
                if (level is null || count >= 4) continue;
                var key = $"{m.MachineId}:{code}";
                if (!_notified.Add(key)) continue;
                count++;
                var title = level == "critical" ? $"Ошибка: {StatusName(code)}" : $"Внимание: {StatusName(code)}";
                notifications.Push(level, title, $"{m.Name} — требуется реакция специалиста.", m.MachineId);
            }
        }
    }
}
