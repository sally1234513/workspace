using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Vending.Desktop.Services;
using Vending.Desktop.Views;
using Vending.Shared;

namespace Vending.Desktop.ViewModels;

// ------------------------------- Администрирование: Торговые автоматы --------------
public partial class MachinesViewModel(ApiClient api, NotificationService notifications) : ViewModelBase, ILoadable
{
    public ObservableCollection<FolderItem> Folders { get; } = [];
    public ObservableCollection<MachineDto> Items { get; } = [];
    public ObservableCollection<int> PageSizes { get; } = [5, 10, 20, 50];
    public DictionariesDto? Dictionaries { get; private set; }

    [ObservableProperty] private FolderItem? _selectedFolder;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private int _pageSize = 10;
    [ObservableProperty] private int _page = 1;
    [ObservableProperty] private int _total;
    [ObservableProperty] private bool _isTileView;
    [ObservableProperty] private string _rangeText = "";

    public int TotalPages => Math.Max(1, (int)Math.Ceiling(Total / (double)PageSize));
    public bool CanPrev => Page > 1;
    public bool CanNext => Page < TotalPages;

    public class FolderItem
    {
        public int CompanyId { get; init; }
        public string Name { get; init; } = "";
        public int Count { get; init; }
        public override string ToString() => $"{Name} ({Count})";
    }

    public async Task LoadAsync()
    {
        await RunAsync(this, async () =>
        {
            Dictionaries ??= await api.GetDictionariesAsync();
            var companies = await api.GetCompaniesAsync();
            var all = await api.GetMachinesAsync(pageSize: 500);
            Folders.Clear();
            Folders.Add(new FolderItem { CompanyId = 0, Name = "Все автоматы", Count = all.Total });
            foreach (var c in companies.Where(c => c.Kind == "franchisee" || c.MachineCount > 0))
                Folders.Add(new FolderItem { CompanyId = c.CompanyId, Name = c.Name, Count = c.MachineCount });
            SelectedFolder ??= Folders[0];
            await LoadPageAsync();
        });
    }

    private async Task LoadPageAsync()
    {
        var result = await api.GetMachinesAsync(string.IsNullOrWhiteSpace(Search) ? null : Search,
            SelectedFolder?.CompanyId, Page, PageSize, "id");
        Items.Clear();
        foreach (var m in result.Items) Items.Add(m);
        Total = result.Total;
        var from = Total == 0 ? 0 : (Page - 1) * PageSize + 1;
        var to = Math.Min(Total, Page * PageSize);
        RangeText = $"Показано {from}–{to} из {Total} записей";
        OnPropertyChanged(nameof(TotalPages));
        OnPropertyChanged(nameof(CanPrev));
        OnPropertyChanged(nameof(CanNext));
    }

    partial void OnSelectedFolderChanged(FolderItem? value) { Page = 1; _ = LoadPageAsync(); }
    partial void OnPageSizeChanged(int value) { Page = 1; _ = LoadPageAsync(); }

    [RelayCommand] private void SetTableView() => IsTileView = false;
    [RelayCommand] private void SetTileView() => IsTileView = true;

    [RelayCommand]
    private async Task SearchAsync() { Page = 1; await RunAsync(this, LoadPageAsync); }

    [RelayCommand]
    private async Task PrevPageAsync() { if (CanPrev) { Page--; await RunAsync(this, LoadPageAsync); } }

    [RelayCommand]
    private async Task NextPageAsync() { if (CanNext) { Page++; await RunAsync(this, LoadPageAsync); } }

    [RelayCommand]
    private Task AddAsync() => OpenEditorAsync(null);

    [RelayCommand]
    private Task EditAsync(MachineDto machine) => OpenEditorAsync(machine);

    private async Task OpenEditorAsync(MachineDto? machine)
    {
        if (AppServices.MainWindow is null || Dictionaries is null) return;
        var vm = new MachineEditViewModel(api, Dictionaries, machine);
        await vm.InitAsync();
        var window = new MachineEditWindow { DataContext = vm };
        if (await window.ShowDialog<bool>(AppServices.MainWindow))
        {
            notifications.Push("info", "Успешно: данные сохранены", machine is null ? $"ТА «{vm.Name}» добавлен в систему." : $"ТА «{vm.Name}» обновлён.", vm.MachineId);
            await LoadAsync();
        }
    }

    [RelayCommand]
    private async Task DeleteAsync(MachineDto machine)
    {
        if (!await AppServices.ConfirmAsync("Удаление торгового автомата",
                $"Вы действительно хотите удалить ТА «{machine.Name}» (серийный номер {machine.SerialNumber})? Действие нельзя отменить.")) return;
        await RunAsync(this, async () =>
        {
            await api.DeleteMachineAsync(machine.MachineId);
            notifications.Push("warning", "ТА удалён", $"ТА «{machine.Name}» удалён из системы.", machine.MachineId);
            await LoadAsync();
        });
    }

    [RelayCommand]
    private async Task UnbindModemAsync(MachineDto machine)
    {
        if (machine.ModemId is null)
        {
            await AppServices.InfoAsync("Отвязка модема", "К этому ТА модем не привязан (значение -1).");
            return;
        }
        if (!await AppServices.ConfirmAsync("Отвязка модема",
                $"Отвязать модем {machine.ModemImei} от ТА «{machine.Name}»? ТА останется в списке, поле модема примет значение -1.")) return;
        await RunAsync(this, async () =>
        {
            await api.UnbindModemAsync(machine.MachineId);
            notifications.Push("info", "Модем отвязан", $"Модем {machine.ModemImei} отвязан от ТА «{machine.Name}». Поле модема: -1.", machine.MachineId);
            await LoadPageAsync();
        });
    }

    [RelayCommand]
    private async Task ExportAsync(string format)
    {
        await RunAsync(this, async () =>
        {
            var q = $"/api/machines/export?format={format}";
            if (!string.IsNullOrWhiteSpace(Search)) q += "&search=" + Uri.EscapeDataString(Search);
            if (SelectedFolder?.CompanyId is > 0) q += "&companyId=" + SelectedFolder.CompanyId;
            var (data, fileName) = await api.DownloadAsync(q);
            var path = await SaveFileAsync(fileName, format);
            if (path is null) return;
            await File.WriteAllBytesAsync(path, data);
            notifications.Push("info", "Экспорт выполнен", $"Файл сохранён: {path}");
        });
    }

    private static async Task<string?> SaveFileAsync(string fileName, string format)
    {
        if (AppServices.MainWindow is null) return null;
        var provider = AppServices.MainWindow.StorageProvider;
        var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = fileName,
            DefaultExtension = format,
            FileTypeChoices = [new FilePickerFileType(format.ToUpper()) { Patterns = [$"*.{format}"] }]
        });
        return file?.TryGetLocalPath();
    }
}

// ------------------------------- Редактор ТА ---------------------------------------
public partial class MachineEditViewModel(ApiClient api, DictionariesDto dictionaries, MachineDto? machine) : ViewModelBase
{
    public bool IsNew => machine is null;
    public string Title => IsNew ? "Добавление торгового автомата" : $"Редактирование ТА «{machine!.Name}»";
    public int? MachineId => machine?.MachineId;

    public ObservableCollection<LookupItem> Companies { get; } = new(dictionaries.Companies);
    public ObservableCollection<MachineModelItem> Models { get; } = [];
    public ObservableCollection<LookupItem> Statuses { get; } = new(dictionaries.Statuses);
    public ObservableCollection<LookupItem> ConnectionTypes { get; } = new(dictionaries.ConnectionTypes);
    public ObservableCollection<LookupItem> Modems { get; } = [new(0, "Без модема (-1)", null)];
    public ObservableCollection<LookupItem> Engineers { get; } = [new(0, "Не выбран", null)];
    public ObservableCollection<string> Categories { get; } = ["Снеки", "Кофе"];

    [ObservableProperty] private string _name = machine?.Name ?? "";
    [ObservableProperty] private LookupItem? _company;
    [ObservableProperty] private MachineModelItem? _model;
    [ObservableProperty] private LookupItem? _status;
    [ObservableProperty] private LookupItem? _connectionType;
    [ObservableProperty] private LookupItem? _modem;
    [ObservableProperty] private LookupItem? _engineer;
    [ObservableProperty] private string _serialNumber = machine?.SerialNumber ?? "";
    [ObservableProperty] private string _inventoryNumber = machine?.InventoryNumber ?? "";
    [ObservableProperty] private string _address = machine?.LocationAddress ?? "";
    [ObservableProperty] private string _place = machine?.LocationPlace ?? "";
    [ObservableProperty] private DateTime? _manufactureDate;
    [ObservableProperty] private DateTime? _commissionedDate;
    [ObservableProperty] private DateTime? _lastVerificationDate;
    [ObservableProperty] private DateTime? _nextServiceDate;
    [ObservableProperty] private DateTime? _inventoryDate;
    [ObservableProperty] private string _verificationIntervalText = machine?.VerificationIntervalMonths?.ToString() ?? "";
    [ObservableProperty] private string _resourceHoursText = machine?.ResourceHours?.ToString() ?? "";
    [ObservableProperty] private string _workedHoursText = machine?.WorkedHours.ToString() ?? "0";
    [ObservableProperty] private string _serviceDurationText = machine?.ServiceDurationHours.ToString() ?? "2";
    [ObservableProperty] private string _cashBalanceText = machine?.CashBalance.ToString("0.00") ?? "0";
    [ObservableProperty] private string _notes = machine?.Notes ?? "";
    [ObservableProperty] private string? _errorMessage;

    public string CreatedDateText => machine is null ? DateTime.Today.ToString("dd.MM.yyyy") : machine.CreatedDate.ToString("dd.MM.yyyy");
    public string ManufacturerName => Model?.ManufacturerName ?? "—";
    public string CountryName => Model?.CountryName ?? "—";
    public string MachineTypeName => Model?.MachineTypeName ?? "—";
    public string NextVerificationText
    {
        get
        {
            if (LastVerificationDate is not { } last || !int.TryParse(VerificationIntervalText, out var months) || months <= 0) return "—";
            return last.AddMonths(months).ToString("dd.MM.yyyy");
        }
    }

    public async Task InitAsync()
    {
        foreach (var m in await api.GetModelsAsync()) Models.Add(m);
        foreach (var m in dictionaries.Modems) Modems.Add(m);
        if (machine?.ModemId is { } mid && Modems.All(x => x.Id != mid))
            Modems.Add(new LookupItem(mid, machine.ModemImei ?? mid.ToString(), null));
        foreach (var e in dictionaries.Engineers) Engineers.Add(e);

        Company = Companies.FirstOrDefault(c => c.Id == machine?.CompanyId) ?? Companies.FirstOrDefault();
        Model = Models.FirstOrDefault(m => m.ModelId == machine?.ModelId) ?? Models.FirstOrDefault();
        Status = Statuses.FirstOrDefault(s => s.Id == machine?.StatusId) ?? Statuses.FirstOrDefault();
        ConnectionType = ConnectionTypes.FirstOrDefault(c => c.Id == machine?.ConnectionTypeId) ?? ConnectionTypes.FirstOrDefault();
        Modem = Modems.FirstOrDefault(m => m.Id == (machine?.ModemId ?? 0)) ?? Modems[0];
        Engineer = Engineers.FirstOrDefault(e => e.Id == (machine?.LastVerifiedBy ?? 0)) ?? Engineers[0];
        ManufactureDate = ToDate(machine?.ManufactureDate ?? DateTime.Today.AddMonths(-3));
        CommissionedDate = ToDate(machine?.CommissionedDate ?? DateTime.Today.AddMonths(-2));
        LastVerificationDate = ToDate(machine?.LastVerificationDate);
        NextServiceDate = ToDate(machine?.NextServiceDate ?? DateTime.Today.AddMonths(1));
        InventoryDate = ToDate(machine?.InventoryDate ?? DateTime.Today);
    }

    private static DateTime? ToDate(DateTime? dt) => dt?.Date;

    partial void OnModelChanged(MachineModelItem? value)
    {
        OnPropertyChanged(nameof(ManufacturerName));
        OnPropertyChanged(nameof(CountryName));
        OnPropertyChanged(nameof(MachineTypeName));
    }

    partial void OnLastVerificationDateChanged(DateTime? value) => OnPropertyChanged(nameof(NextVerificationText));
    partial void OnVerificationIntervalTextChanged(string value) => OnPropertyChanged(nameof(NextVerificationText));

    [RelayCommand]
    private async Task SaveAsync(Window window)
    {
        ErrorMessage = null;
        if (string.IsNullOrWhiteSpace(Name)) { ErrorMessage = "Укажите название автомата"; return; }
        if (string.IsNullOrWhiteSpace(SerialNumber)) { ErrorMessage = "Укажите серийный номер"; return; }
        if (string.IsNullOrWhiteSpace(InventoryNumber)) { ErrorMessage = "Укажите инвентарный номер"; return; }
        if (string.IsNullOrWhiteSpace(Address)) { ErrorMessage = "Укажите адрес установки"; return; }
        if (ManufactureDate is null || CommissionedDate is null) { ErrorMessage = "Укажите даты изготовления и ввода в эксплуатацию"; return; }
        if (Company is null || Model is null || Status is null || ConnectionType is null) { ErrorMessage = "Заполните обязательные списки"; return; }
        if (!int.TryParse(ServiceDurationText, out var serviceHours) || serviceHours is < 1 or > 20) { ErrorMessage = "Время обслуживания должно быть от 1 до 20 часов"; return; }
        int? resource = null;
        if (!string.IsNullOrWhiteSpace(ResourceHoursText))
        {
            if (!int.TryParse(ResourceHoursText, out var r) || r <= 0) { ErrorMessage = "Ресурс ТА должен быть положительным числом"; return; }
            resource = r;
        }
        if (!int.TryParse(WorkedHoursText, out var worked) || worked < 0) { ErrorMessage = "Наработка должна быть неотрицательным числом"; return; }
        int? interval = null;
        if (!string.IsNullOrWhiteSpace(VerificationIntervalText))
        {
            if (!int.TryParse(VerificationIntervalText, out var it) || it <= 0) { ErrorMessage = "Межповерочный интервал должен быть положительным числом"; return; }
            if (LastVerificationDate is null) { ErrorMessage = "Для расчёта следующей поверки укажите дату последней поверки"; return; }
            interval = it;
        }
        if (!decimal.TryParse(CashBalanceText, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.GetCultureInfo("ru-RU"), out var cash)
            && !decimal.TryParse(CashBalanceText, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out cash))
        { ErrorMessage = "Некорректная сумма на счету"; return; }

        var dto = new MachineEditDto(MachineId, Name.Trim(), Company.Id, Model.ModelId, Modem?.Id is > 0 ? Modem.Id : null,
            Status.Id, ConnectionType.Id, Address.Trim(), string.IsNullOrWhiteSpace(Place) ? null : Place.Trim(),
            SerialNumber.Trim(), InventoryNumber.Trim(), ManufactureDate.Value, CommissionedDate.Value,
            LastVerificationDate, interval, resource, worked,
            NextServiceDate, serviceHours, InventoryDate,
            Engineer?.Id is > 0 ? Engineer.Id : null, cash, string.IsNullOrWhiteSpace(Notes) ? null : Notes);

        IsBusy = true;
        try
        {
            if (IsNew) await api.CreateMachineAsync(dto);
            else await api.UpdateMachineAsync(machine!.MachineId, dto);
            window.Close(true);
        }
        catch (ApiException ex) { ErrorMessage = ex.Message; }
        catch (Exception ex) { ErrorMessage = "Ошибка: " + ex.Message; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private static void Cancel(Window window) => window.Close(false);
}
