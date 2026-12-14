using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Vending.Desktop.Services;
using Vending.Shared;

namespace Vending.Desktop.ViewModels;

public record BarItem(string Label, string Value, double Percent, string? Extra = null);

// ------------------------------- Детальные отчёты ----------------------------------
public partial class ReportsViewModel(ApiClient api) : ViewModelBase, ILoadable
{
    private static readonly CultureInfo Ru = new("ru-RU");

    [ObservableProperty] private DateTimeOffset? _from = DateTimeOffset.Now.AddDays(-29);
    [ObservableProperty] private DateTimeOffset? _to = DateTimeOffset.Now;
    [ObservableProperty] private LookupItem? _selectedCompany;
    [ObservableProperty] private ReportsDto? _data;
    [ObservableProperty] private int _selectedTab;

    public ObservableCollection<LookupItem> Companies { get; } = [new(0, "Все компании", "")];
    public ObservableCollection<BarItem> MachineBars { get; } = [];
    public ObservableCollection<BarItem> ProductBars { get; } = [];
    public ObservableCollection<BarItem> PeakBars { get; } = [];
    public ObservableCollection<BarItem> PaymentBars { get; } = [];
    public ObservableCollection<ServiceRecordDto> Services { get; } = [];

    public async Task LoadAsync()
    {
        if (Companies.Count == 1)
            foreach (var c in await api.GetCompaniesAsync()) Companies.Add(new LookupItem(c.CompanyId, c.Name, c.Kind));
        SelectedCompany ??= Companies[0];
        await RefreshAsync();
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await RunAsync(this, async () =>
        {
            var from = From?.DateTime ?? DateTime.Today.AddDays(-29);
            var to = To?.DateTime ?? DateTime.Today;
            Data = await api.GetReportsAsync(from, to, SelectedCompany?.Id);
            Fill(MachineBars, Data.ByMachine.Select(m => (m.Name, m.Amount, 0.0, $"{m.CompanyName} · доля {m.Share:0.#} %")));
            Fill(ProductBars, Data.TopProducts.Take(10).Select(p => (p.Name, p.Amount, 0.0, $"{p.Quantity} шт.")));
            Fill(PaymentBars, Data.ByPayment.Select(p => (p.Method, p.Amount, 0.0, $"{p.Count} шт.")));
            Fill(PeakBars, Data.PeakHours.Select(h => ($"{h.Hour:00}:00", h.Amount, 0.0, $"{h.Count} шт.")));
            Services.Clear();
            foreach (var s in Data.Services) Services.Add(s);
        });
    }

    private static void Fill(ObservableCollection<BarItem> target, IEnumerable<(string Label, decimal Amount, double Percent, string Extra)> source)
    {
        target.Clear();
        var list = source.ToList();
        var max = list.Count == 0 ? 1m : list.Max(x => x.Amount);
        foreach (var (label, amount, percent, extra) in list)
            target.Add(new BarItem(label, amount.ToString("N2", Ru) + " ₽", percent > 0 ? percent : (double)(amount / max * 100), extra));
    }
}

// ------------------------------- Учёт ТМЦ ------------------------------------------
public partial class TmcViewModel(ApiClient api) : ViewModelBase, ILoadable
{
    public ObservableCollection<TmcItemDto> Items { get; } = [];
    public ObservableCollection<TmcMovementDto> Movements { get; } = [];
    public ObservableCollection<LookupItem> Categories { get; } = [];
    public ObservableCollection<LookupItem> Machines { get; } = [new(0, "Склад (без ТА)", "")];
    public ObservableCollection<LookupItem> MovementTypes { get; } =
    [
        new(1, "Приход", "in"), new(2, "Расход", "out"), new(3, "Списание", "writeoff")
    ];

    [ObservableProperty] private int _selectedTab;
    [ObservableProperty] private TmcItemDto? _selectedItem;
    [ObservableProperty] private LookupItem? _selectedType;
    [ObservableProperty] private LookupItem? _selectedMachine;
    [ObservableProperty] private decimal _quantity = 1;
    [ObservableProperty] private string _comment = "";
    [ObservableProperty] private string? _message;

    public async Task LoadAsync()
    {
        await RunAsync(this, async () =>
        {
            Items.Clear();
            foreach (var i in await api.GetTmcItemsAsync()) Items.Add(i);
            Movements.Clear();
            foreach (var m in await api.GetTmcMovementsAsync()) Movements.Add(m);
            if (Categories.Count == 0)
            {
                foreach (var c in await api.GetTmcCategoriesAsync()) Categories.Add(c);
                var dict = await api.GetDictionariesAsync();
                Machines.Clear();
                Machines.Add(new LookupItem(0, "Склад (без ТА)", ""));
                foreach (var m in dict.Models) { }
                var machines = await api.GetMachinesAsync(pageSize: 200);
                foreach (var m in machines.Items) Machines.Add(new LookupItem(m.MachineId, m.Name, null));
            }
            SelectedType ??= MovementTypes[1];
            SelectedMachine ??= Machines[0];
            SelectedItem ??= Items.FirstOrDefault();
        });
    }

    [RelayCommand]
    private async Task AddMovementAsync()
    {
        Message = null;
        if (SelectedItem is null || SelectedType is null || Quantity <= 0)
        {
            Message = "Выберите ТМЦ, тип движения и укажите количество больше нуля";
            return;
        }
        await RunAsync(this, async () =>
        {
            await api.AddTmcMovementAsync(new TmcMovementCreateDto(SelectedItem.ItemId,
                SelectedMachine?.Id is > 0 ? SelectedMachine.Id : null, SelectedType.Extra!, Quantity, string.IsNullOrWhiteSpace(Comment) ? null : Comment));
            Message = "Движение зарегистрировано";
            Comment = "";
            await LoadAsync();
        });
    }
}
