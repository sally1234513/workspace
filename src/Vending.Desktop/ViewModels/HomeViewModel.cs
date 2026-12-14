using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Vending.Desktop.Services;
using Vending.Shared;

namespace Vending.Desktop.ViewModels;

public record SummaryRow(string Label, string Value, string Extra);

// ------------------------------- Главная -------------------------------------------
public partial class HomeViewModel(ApiClient api, NotificationService notifications) : ViewModelBase, ILoadable
{
    private static readonly CultureInfo Ru = new("ru-RU");
    private readonly string _settingsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VendingDesktop", "tiles.json");

    [ObservableProperty] private DashboardDto? _data;
    [ObservableProperty] private bool _showAmount = true;
    [ObservableProperty] private string _workingPath = "";
    [ObservableProperty] private string _brokenPath = "";
    [ObservableProperty] private string _servicePath = "";
    [ObservableProperty] private string _efficiencyColor = "#16A34A";

    public ObservableCollection<TileViewModel> Tiles { get; } = [];
    public ObservableCollection<TileViewModel> HiddenTiles { get; } = [];
    [ObservableProperty] private AvaloniaList<Point> _chartPoints = [];
    [ObservableProperty] private AvaloniaList<Point> _areaPoints = [];
    public ObservableCollection<string> ChartLabels { get; } = [];
    public ObservableCollection<SummaryRow> SummaryRows { get; } = [];
    public ObservableCollection<NewsDto> News { get; } = [];
    public string[] ChartValues { get; private set; } = [];

    public const double ChartWidth = 336;
    public const double ChartHeight = 150;

    public bool ShowQuantity
    {
        get => !ShowAmount;
        set => ShowAmount = !value;
    }

    public HomeViewModel Init()
    {
        Tiles.Add(new TileViewModel(this, "efficiency", "Эффективность сети"));
        Tiles.Add(new TileViewModel(this, "status", "Состояние сети"));
        Tiles.Add(new TileViewModel(this, "summary", "Сводка"));
        Tiles.Add(new TileViewModel(this, "dynamics", "Динамика продаж за последние 10 дней"));
        Tiles.Add(new TileViewModel(this, "news", "Новости"));
        LoadSettings();
        return this;
    }

    public async Task LoadAsync()
    {
        await RunAsync(this, async () =>
        {
            Data = await api.GetDashboardAsync();
            BuildDonut();
            BuildChart();
            BuildSummary();
            News.Clear();
            foreach (var n in Data.News) News.Add(n);
            OnPropertyChanged(nameof(WorkingText));
            OnPropertyChanged(nameof(TotalText));
            OnPropertyChanged(nameof(WorkingPercent));
            OnPropertyChanged(nameof(BrokenPercent));
            OnPropertyChanged(nameof(ServicePercent));
            RefreshHidden();
        });
    }

    [ObservableProperty] private bool _isSettingsOpen;

    partial void OnShowAmountChanged(bool value)
    {
        BuildChart();
        OnPropertyChanged(nameof(ShowQuantity));
    }

    [RelayCommand] private void ToggleSettings() => IsSettingsOpen = !IsSettingsOpen;

    // ------------------------------- Диаграмма состояний ---------------------------
    private void BuildDonut()
    {
        WorkingPath = ""; BrokenPath = ""; ServicePath = "";
        if (Data is null || Data.TotalMachines == 0) return;
        var angle = -Math.PI / 2;
        WorkingPath = Segment(ref angle, Data.WorkingCount, Data.TotalMachines);
        BrokenPath = Segment(ref angle, Data.BrokenCount, Data.TotalMachines);
        ServicePath = Segment(ref angle, Data.ServiceCount, Data.TotalMachines);
        EfficiencyColor = Data.EfficiencyPercent >= 80 ? "#16A34A" : Data.EfficiencyPercent >= 50 ? "#F59E0B" : "#DC2626";
    }

    private static string Segment(ref double angle, int count, int total)
    {
        if (count <= 0) return "";
        const double cx = 60, cy = 60, ro = 56, ri = 34;
        var sweep = 2 * Math.PI * count / total;
        var a2 = angle + sweep;
        var large = sweep > Math.PI ? 1 : 0;
        string P(double r, double a) => $"{(cx + r * Math.Cos(a)).ToString("0.##", CultureInfo.InvariantCulture)},{(cy + r * Math.Sin(a)).ToString("0.##", CultureInfo.InvariantCulture)}";
        var path = $"M {P(ro, angle)} A {ro} {ro} 0 {large} 1 {P(ro, a2)} L {P(ri, a2)} A {ri} {ri} 0 {large} 0 {P(ri, angle)} Z";
        angle = a2;
        return path;
    }

    private void BuildSummary()
    {
        if (Data is null) return;
        SummaryRows.Clear();
        SummaryRows.Add(new SummaryRow("Продажи за сегодня", Data.SalesToday.ToString("N2", Ru) + " ₽", $"({Data.SalesCountToday} шт.)"));
        SummaryRows.Add(new SummaryRow("Продажи за неделю", Data.SalesWeek.ToString("N2", Ru) + " ₽", ""));
        SummaryRows.Add(new SummaryRow("Продажи за 30 дней", Data.SalesMonth.ToString("N2", Ru) + " ₽", ""));
        SummaryRows.Add(new SummaryRow("Инкассация за неделю", Data.CollectedWeek.ToString("N2", Ru) + " ₽", ""));
        SummaryRows.Add(new SummaryRow("Деньги в автоматах", Data.CashInMachines.ToString("N2", Ru) + " ₽", ""));
        SummaryRows.Add(new SummaryRow("Обслуживаний за неделю", Data.ServicesWeek.ToString(), "ТА"));
        SummaryRows.Add(new SummaryRow("Новых заявок", Data.OrdersNew.ToString(), "шт."));
    }

    public string WorkingText => Data is null ? "" : $"Работает {Data.WorkingCount} из {Data.TotalMachines} автоматов";
    public string TotalText => Data is null ? "" : $"Всего ТА в сети: {Data.TotalMachines}";
    public string WorkingPercent => Data is null || Data.TotalMachines == 0 ? "" : (Data.WorkingCount * 100.0 / Data.TotalMachines).ToString("0.#", Ru) + " %";
    public string BrokenPercent => Data is null || Data.TotalMachines == 0 ? "" : (Data.BrokenCount * 100.0 / Data.TotalMachines).ToString("0.#", Ru) + " %";
    public string ServicePercent => Data is null || Data.TotalMachines == 0 ? "" : (Data.ServiceCount * 100.0 / Data.TotalMachines).ToString("0.#", Ru) + " %";

    [RelayCommand] private void SetAmount() => ShowAmount = true;
    [RelayCommand] private void SetQuantity() => ShowAmount = false;

    // ------------------------------- График продаж ---------------------------------
    private void BuildChart()
    {
        ChartLabels.Clear();
        if (Data is null) { ChartPoints = []; AreaPoints = []; return; }
        var values = Data.SalesDynamics.Select(p => ShowAmount ? (double)p.Amount : p.Count).ToArray();
        ChartValues = values.Select(v => ShowAmount ? v.ToString("N0", Ru) : v.ToString("N0", Ru)).ToArray();
        var max = values.Length == 0 ? 1 : Math.Max(1, values.Max());
        var n = values.Length;
        var line = new AvaloniaList<Point>();
        for (var i = 0; i < n; i++)
        {
            var x = n == 1 ? ChartWidth / 2 : i * ChartWidth / (n - 1);
            var y = ChartHeight - 18 - values[i] / max * (ChartHeight - 36);
            line.Add(new Point(x, y));
            ChartLabels.Add(Data.SalesDynamics[i].Date.ToString("dd.MM"));
        }
        var area = new AvaloniaList<Point>();
        if (line.Count > 1)
        {
            area.Add(new Point(0, ChartHeight - 18));
            foreach (var p in line) area.Add(p);
            area.Add(new Point(ChartWidth, ChartHeight - 18));
        }
        ChartPoints = line;
        AreaPoints = area;
        OnPropertyChanged(nameof(ChartValues));
        OnPropertyChanged(nameof(ChartMaxText));
    }

    public string ChartMaxText
    {
        get
        {
            if (Data is null || Data.SalesDynamics.Count == 0) return "";
            var max = ShowAmount ? Data.SalesDynamics.Max(p => p.Amount) : Data.SalesDynamics.Max(p => p.Count);
            return ShowAmount ? max.ToString("N0", Ru) + " ₽" : max.ToString("N0", Ru) + " шт.";
        }
    }

    // ------------------------------- Управление плитками ---------------------------
    public void MoveTile(string fromKey, string toKey)
    {
        var from = Tiles.FirstOrDefault(t => t.Key == fromKey);
        var to = Tiles.FirstOrDefault(t => t.Key == toKey);
        if (from is null || to is null || from == to) return;
        Tiles.Move(Tiles.IndexOf(from), Tiles.IndexOf(to));
        SaveSettings();
    }

    [RelayCommand]
    private void HideTile(TileViewModel tile)
    {
        tile.IsVisible = false;
        RefreshHidden();
        SaveSettings();
    }

    [RelayCommand]
    private void ShowTile(TileViewModel tile)
    {
        tile.IsVisible = true;
        RefreshHidden();
        SaveSettings();
    }

    [RelayCommand]
    private void ResetTiles()
    {
        foreach (var t in Tiles) t.IsVisible = true;
        var order = new[] { "efficiency", "status", "summary", "dynamics", "news" };
        for (var i = 0; i < order.Length; i++)
        {
            var tile = Tiles.FirstOrDefault(t => t.Key == order[i]);
            if (tile is not null) Tiles.Move(Tiles.IndexOf(tile), i);
        }
        RefreshHidden();
        SaveSettings();
    }

    private void RefreshHidden()
    {
        HiddenTiles.Clear();
        foreach (var t in Tiles.Where(t => !t.IsVisible)) HiddenTiles.Add(t);
    }

    private void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_settingsFile)!);
            var state = Tiles.Select(t => new { t.Key, t.IsVisible }).ToList();
            File.WriteAllText(_settingsFile, JsonSerializer.Serialize(state));
        }
        catch { /* ignore */ }
    }

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(_settingsFile)) return;
            var state = JsonSerializer.Deserialize<List<TileState>>(File.ReadAllText(_settingsFile));
            if (state is null) return;
            foreach (var s in state)
            {
                var tile = Tiles.FirstOrDefault(t => t.Key == s.Key);
                if (tile is null) continue;
                tile.IsVisible = s.IsVisible;
                Tiles.Move(Tiles.IndexOf(tile), Math.Min(Tiles.Count - 1, state.IndexOf(s)));
            }
        }
        catch { /* ignore */ }
    }

    private record TileState(string Key, bool IsVisible);

    // ------------------------------- Демонстрация уведомлений ----------------------
    [RelayCommand]
    private void TestNotifications()
    {
        notifications.Push("info", "Успешно: Товар выдан", "Спасибо за покупку!", 11);
        notifications.Push("warning", "Внимание: Заканчивается товар A1", "Осталось 2 шт.", 9);
        notifications.Push("critical", "Ошибка: Нет сдачи", "Используйте точную сумму.", 4);
    }

    [RelayCommand]
    private Task RefreshAsync() => LoadAsync();
}
