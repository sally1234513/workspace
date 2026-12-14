using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Vending.Desktop.Services;
using Vending.Shared;

namespace Vending.Desktop.ViewModels;

// ------------------------------- Компании ------------------------------------------
public partial class CompaniesViewModel(ApiClient api) : ViewModelBase, ILoadable
{
    public ObservableCollection<CompanyDto> Items { get; } = [];
    public ObservableCollection<LookupItem> Kinds { get; } = [new(1, "Франчайзи", "franchisee"), new(2, "Франчайзер", "franchisor")];

    [ObservableProperty] private CompanyDto? _selected;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private LookupItem? _kind;
    [ObservableProperty] private string _inn = "";
    [ObservableProperty] private string _address = "";
    [ObservableProperty] private string _phone = "";
    [ObservableProperty] private string _email = "";
    [ObservableProperty] private bool _isActive = true;
    [ObservableProperty] private string? _message;

    public bool IsNew => Selected is null;

    public async Task LoadAsync() => await RunAsync(this, async () =>
    {
        Items.Clear();
        foreach (var c in await api.GetCompaniesAsync()) Items.Add(c);
        if (Kind is null) { Kind = Kinds[0]; New(); }
    });

    [RelayCommand] private void New() { Selected = null; Name = ""; Inn = ""; Address = ""; Phone = ""; Email = ""; IsActive = true; Kind = Kinds[0]; Message = null; }

    [RelayCommand]
    private void Edit(CompanyDto c)
    {
        Selected = c; Name = c.Name; Inn = c.Inn ?? ""; Address = c.Address ?? ""; Phone = c.Phone ?? ""; Email = c.Email ?? ""; IsActive = c.IsActive;
        Kind = Kinds.FirstOrDefault(k => k.Extra == c.Kind) ?? Kinds[0];
        Message = null;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        Message = null;
        if (string.IsNullOrWhiteSpace(Name)) { Message = "Укажите название компании"; return; }
        await RunAsync(this, async () =>
        {
            var dto = new CompanyEditDto(Selected?.CompanyId, Name.Trim(), Kind?.Extra ?? "franchisee",
                string.IsNullOrWhiteSpace(Inn) ? null : Inn.Trim(), Address, Phone, Email, IsActive);
            if (Selected is null) await api.CreateCompanyAsync(dto); else await api.UpdateCompanyAsync(Selected.CompanyId, dto);
            Message = "Сохранено";
            await LoadAsync();
        });
    }

    [RelayCommand]
    private async Task DeleteAsync(CompanyDto c)
    {
        if (!await AppServices.ConfirmAsync("Удаление компании", $"Удалить компанию «{c.Name}»?")) return;
        await RunAsync(this, async () => { await api.DeleteCompanyAsync(c.CompanyId); await LoadAsync(); });
    }
}

// ------------------------------- Пользователи --------------------------------------
public partial class ModelCheck : ObservableObject
{
    public int ModelId { get; }
    public string Name { get; }
    [ObservableProperty] private bool _isChecked;
    public ModelCheck(int id, string name, bool isChecked) { ModelId = id; Name = name; _isChecked = isChecked; }
}

public partial class UsersViewModel(ApiClient api) : ViewModelBase, ILoadable
{
    public ObservableCollection<UserDto> Items { get; } = [];
    public ObservableCollection<LookupItem> Companies { get; } = [];
    public ObservableCollection<LookupItem> Roles { get; } = [];
    public ObservableCollection<ModelCheck> Models { get; } = [];

    [ObservableProperty] private UserDto? _selected;
    [ObservableProperty] private string _lastName = "";
    [ObservableProperty] private string _firstName = "";
    [ObservableProperty] private string _middleName = "";
    [ObservableProperty] private string _email = "";
    [ObservableProperty] private string _phone = "";
    [ObservableProperty] private string _employeeNumber = "";
    [ObservableProperty] private string _password = "";
    [ObservableProperty] private bool _isActive = true;
    [ObservableProperty] private LookupItem? _company;
    [ObservableProperty] private LookupItem? _role;
    [ObservableProperty] private string? _message;

    public bool IsNew => Selected is null;
    public bool IsEngineer => Role?.Extra == "engineer";

    public async Task LoadAsync() => await RunAsync(this, async () =>
    {
        if (Companies.Count == 0)
        {
            var dict = await api.GetDictionariesAsync();
            foreach (var c in dict.Companies) Companies.Add(c);
            foreach (var r in dict.Roles) Roles.Add(r);
            foreach (var m in await api.GetModelsAsync()) Models.Add(new ModelCheck(m.ModelId, m.Name, false));
        }
        Items.Clear();
        foreach (var u in await api.GetUsersAsync()) Items.Add(u);
        if (Company is null) New();
    });

    partial void OnRoleChanged(LookupItem? value) => OnPropertyChanged(nameof(IsEngineer));

    [RelayCommand]
    private void New()
    {
        Selected = null; LastName = ""; FirstName = ""; MiddleName = ""; Email = ""; Phone = ""; EmployeeNumber = ""; Password = ""; IsActive = true;
        Company = Companies.FirstOrDefault(); Role = Roles.FirstOrDefault(r => r.Extra == "operator");
        foreach (var m in Models) m.IsChecked = false;
        Message = null;
    }

    [RelayCommand]
    private void Edit(UserDto u)
    {
        Selected = u; LastName = u.LastName; FirstName = u.FirstName; MiddleName = u.MiddleName ?? ""; Email = u.Email;
        Phone = u.Phone ?? ""; EmployeeNumber = u.EmployeeNumber ?? ""; Password = ""; IsActive = u.IsActive;
        Company = Companies.FirstOrDefault(c => c.Id == u.CompanyId);
        Role = Roles.FirstOrDefault(r => r.Id == u.RoleId);
        foreach (var m in Models) m.IsChecked = u.ModelIds?.Contains(m.ModelId) == true;
        Message = null;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        Message = null;
        if (string.IsNullOrWhiteSpace(LastName) || string.IsNullOrWhiteSpace(FirstName)) { Message = "Укажите фамилию и имя"; return; }
        if (string.IsNullOrWhiteSpace(Email)) { Message = "Укажите email"; return; }
        if (IsNew && Password.Length < 6) { Message = "Пароль должен содержать не менее 6 символов"; return; }
        if (Company is null || Role is null) { Message = "Выберите компанию и роль"; return; }
        await RunAsync(this, async () =>
        {
            var dto = new UserEditDto(Selected?.UserId, Company.Id, Role.Id, LastName.Trim(), FirstName.Trim(),
                string.IsNullOrWhiteSpace(MiddleName) ? null : MiddleName.Trim(), Email.Trim(), Phone, EmployeeNumber,
                string.IsNullOrWhiteSpace(Password) ? null : Password, IsActive,
                Role.Extra == "engineer" ? Models.Where(m => m.IsChecked).Select(m => m.ModelId).ToArray() : []);
            if (Selected is null) await api.CreateUserAsync(dto); else await api.UpdateUserAsync(Selected.UserId, dto);
            Message = "Сохранено";
            await LoadAsync();
        });
    }

    [RelayCommand]
    private async Task DeleteAsync(UserDto u)
    {
        if (!await AppServices.ConfirmAsync("Деактивация пользователя", $"Деактивировать учётную запись «{u.FullName}»?")) return;
        await RunAsync(this, async () => { await api.DeleteUserAsync(u.UserId); await LoadAsync(); });
    }
}

// ------------------------------- Модемы --------------------------------------------
public partial class ModemsViewModel(ApiClient api) : ViewModelBase, ILoadable
{
    public ObservableCollection<ModemDto> Items { get; } = [];
    public ObservableCollection<LookupItem> Providers { get; } = [];

    [ObservableProperty] private ModemDto? _selected;
    [ObservableProperty] private string _imei = "";
    [ObservableProperty] private string _model = "";
    [ObservableProperty] private LookupItem? _provider;
    [ObservableProperty] private bool _isActive = true;
    [ObservableProperty] private DateTimeOffset? _installedAt = DateTimeOffset.Now;
    [ObservableProperty] private string? _message;

    public bool IsNew => Selected is null;

    public async Task LoadAsync() => await RunAsync(this, async () =>
    {
        if (Providers.Count == 0) foreach (var p in await api.GetProvidersAsync()) Providers.Add(p);
        Items.Clear();
        foreach (var m in await api.GetModemsAsync()) Items.Add(m);
        if (Provider is null) New();
    });

    [RelayCommand]
    private void New() { Selected = null; Imei = ""; Model = ""; IsActive = true; InstalledAt = DateTimeOffset.Now; Provider = Providers.FirstOrDefault(); Message = null; }

    [RelayCommand]
    private void Edit(ModemDto m)
    {
        Selected = m; Imei = m.Imei; Model = m.Model; IsActive = m.IsActive; InstalledAt = new DateTimeOffset(m.InstalledAt.Date);
        Provider = Providers.FirstOrDefault(p => p.Id == m.ProviderId); Message = null;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        Message = null;
        if (Imei.Trim().Length != 15 || !Imei.Trim().All(char.IsDigit)) { Message = "IMEI должен состоять из 15 цифр"; return; }
        if (Provider is null) { Message = "Выберите провайдера"; return; }
        await RunAsync(this, async () =>
        {
            var dto = new ModemEditDto(Selected?.ModemId, Imei.Trim(), Model.Trim(), Provider.Id, IsActive, (InstalledAt ?? DateTimeOffset.Now).DateTime);
            if (Selected is null) await api.CreateModemAsync(dto); else await api.UpdateModemAsync(Selected.ModemId, dto);
            Message = "Сохранено";
            await LoadAsync();
        });
    }

    [RelayCommand]
    private async Task DeleteAsync(ModemDto m)
    {
        if (!await AppServices.ConfirmAsync("Удаление модема", $"Удалить модем {m.Imei}?")) return;
        await RunAsync(this, async () => { await api.DeleteModemAsync(m.ModemId); await LoadAsync(); });
    }
}

// ------------------------------- Дополнительные (модели, новости) ------------------
public partial class ExtraViewModel(ApiClient api) : ViewModelBase, ILoadable
{
    public ObservableCollection<MachineModelItem> Models { get; } = [];
    public ObservableCollection<NewsDto> News { get; } = [];
    public ObservableCollection<LookupItem> Manufacturers { get; } = [];
    public ObservableCollection<LookupItem> Countries { get; } = [];
    public ObservableCollection<LookupItem> MachineTypes { get; } = [];
    public ObservableCollection<string> Categories { get; } = ["Снеки", "Кофе"];

    [ObservableProperty] private MachineModelItem? _selectedModel;
    [ObservableProperty] private string _modelName = "";
    [ObservableProperty] private LookupItem? _manufacturer;
    [ObservableProperty] private LookupItem? _country;
    [ObservableProperty] private LookupItem? _machineType;
    [ObservableProperty] private string _category = "Снеки";

    [ObservableProperty] private NewsDto? _selectedNews;
    [ObservableProperty] private string _newsTitle = "";
    [ObservableProperty] private string _newsBody = "";
    [ObservableProperty] private string? _message;

    public async Task LoadAsync() => await RunAsync(this, async () =>
    {
        if (Manufacturers.Count == 0)
        {
            var dict = await api.GetDictionariesAsync();
            foreach (var m in dict.Manufacturers) Manufacturers.Add(m);
            foreach (var c in dict.Countries) Countries.Add(c);
            foreach (var t in dict.MachineTypes) MachineTypes.Add(t);
        }
        Models.Clear();
        foreach (var m in await api.GetModelsAsync()) Models.Add(m);
        News.Clear();
        foreach (var n in await api.GetNewsAsync()) News.Add(n);
        if (Manufacturer is null) NewModel();
    });

    [RelayCommand]
    private void NewModel()
    {
        SelectedModel = null; ModelName = ""; Manufacturer = Manufacturers.FirstOrDefault(); Country = Countries.FirstOrDefault();
        MachineType = MachineTypes.FirstOrDefault(); Category = "Снеки"; Message = null;
    }

    [RelayCommand]
    private void EditModel(MachineModelItem m)
    {
        SelectedModel = m; ModelName = m.Name; Category = m.Category;
        Manufacturer = Manufacturers.FirstOrDefault(x => x.Id == m.ManufacturerId);
        Country = Countries.FirstOrDefault(x => x.Id == m.CountryId);
        MachineType = MachineTypes.FirstOrDefault(x => x.Id == m.MachineTypeId);
        Message = null;
    }

    [RelayCommand]
    private async Task SaveModelAsync()
    {
        Message = null;
        if (string.IsNullOrWhiteSpace(ModelName) || Manufacturer is null || Country is null || MachineType is null) { Message = "Заполните все поля модели"; return; }
        await RunAsync(this, async () =>
        {
            var dto = new MachineModelEdit(ModelName.Trim(), Manufacturer.Id, Country.Id, MachineType.Id, Category);
            if (SelectedModel is null) await api.CreateModelAsync(dto); else await api.UpdateModelAsync(SelectedModel.ModelId, dto);
            Message = "Модель сохранена";
            await LoadAsync();
        });
    }

    [RelayCommand]
    private async Task DeleteModelAsync(MachineModelItem m)
    {
        if (!await AppServices.ConfirmAsync("Удаление модели", $"Удалить модель «{m.Name}»?")) return;
        await RunAsync(this, async () => { await api.DeleteModelAsync(m.ModelId); await LoadAsync(); });
    }

    [RelayCommand]
    private void NewNews() { SelectedNews = null; NewsTitle = ""; NewsBody = ""; }

    [RelayCommand]
    private void EditNews(NewsDto n) { SelectedNews = n; NewsTitle = n.Title; NewsBody = n.Body; }

    [RelayCommand]
    private async Task SaveNewsAsync()
    {
        Message = null;
        if (string.IsNullOrWhiteSpace(NewsTitle)) { Message = "Укажите заголовок новости"; return; }
        await RunAsync(this, async () =>
        {
            var dto = new NewsEditDto(SelectedNews?.NewsId, NewsTitle.Trim(), NewsBody);
            if (SelectedNews is null) await api.CreateNewsAsync(dto); else await api.UpdateNewsAsync(SelectedNews.NewsId, dto);
            Message = "Новость сохранена";
            await LoadAsync();
        });
    }

    [RelayCommand]
    private async Task DeleteNewsAsync(NewsDto n)
    {
        if (!await AppServices.ConfirmAsync("Удаление новости", $"Удалить новость «{n.Title}»?")) return;
        await RunAsync(this, async () => { await api.DeleteNewsAsync(n.NewsId); await LoadAsync(); });
    }
}

// ------------------------------- Профиль сотрудника --------------------------------
public partial class ProfileViewModel(ApiClient api, UserDto user) : ViewModelBase
{
    public UserDto User { get; } = user;
    public string Initials => $"{User.FirstName.FirstOrDefault()}{User.LastName.FirstOrDefault()}";
    [ObservableProperty] private Bitmap? _photo;

    public async Task InitAsync()
    {
        if (string.IsNullOrWhiteSpace(User.PhotoUrl)) return;
        try
        {
            await using var stream = await api.GetStreamAsync(User.PhotoUrl);
            var bitmap = new Bitmap(stream);
            Dispatcher.UIThread.Post(() => Photo = bitmap);
        }
        catch { /* ignore */ }
    }
}
