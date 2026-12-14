using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Vending.Desktop.Services;
using Vending.Shared;

namespace Vending.Desktop.ViewModels;

public partial class ViewModelBase : ObservableObject
{
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _statusMessage;

    protected static async Task RunAsync(ViewModelBase vm, Func<Task> action)
    {
        if (vm.IsBusy) return;
        vm.IsBusy = true;
        try { await action(); }
        catch (ApiException ex) { vm.StatusMessage = ex.Message; }
        catch (Exception ex) { vm.StatusMessage = "Ошибка: " + ex.Message; }
        finally { vm.IsBusy = false; }
    }
}

// ------------------------------- Пункты бокового меню ------------------------------
public partial class MenuItemViewModel : ObservableObject
{
    public MenuItemViewModel(string key, string title, string icon)
    {
        Key = key; Title = title; Icon = icon;
        NavigateCommand = new RelayCommand(() => Navigate?.Invoke(this));
        ToggleCommand = new RelayCommand(() => IsExpanded = !IsExpanded);
    }

    public string Key { get; }
    public string Title { get; }
    public string Icon { get; }
    public ObservableCollection<MenuItemViewModel> Children { get; } = [];
    public bool HasChildren => Children.Count > 0;
    public IRelayCommand NavigateCommand { get; }
    public IRelayCommand ToggleCommand { get; }
    public Action<MenuItemViewModel>? Navigate { get; set; }

    [ObservableProperty] private bool _isExpanded = true;
    [ObservableProperty] private bool _isSelected;
}

// ------------------------------- Плитки главной страницы ---------------------------
public partial class TileViewModel(HomeViewModel home, string key, string title) : ObservableObject
{
    public HomeViewModel Home { get; } = home;
    public string Key { get; } = key;
    public string Title { get; } = title;
    [ObservableProperty] private bool _isVisible = true;
}

// ------------------------------- Вход ----------------------------------------------
public partial class LoginViewModel(ApiClient api) : ViewModelBase
{
    [ObservableProperty] private string _email = "admin@vendset.ru";
    [ObservableProperty] private string _password = "";
    [ObservableProperty] private string? _errorMessage;

    public event Action<LoginResponse>? LoginSucceeded;

    [RelayCommand]
    private async Task LoginAsync()
    {
        ErrorMessage = null;
        if (string.IsNullOrWhiteSpace(Email) || string.IsNullOrWhiteSpace(Password))
        {
            ErrorMessage = "Введите логин и пароль";
            return;
        }
        IsBusy = true;
        try
        {
            var resp = await api.LoginAsync(Email.Trim(), Password);
            LoginSucceeded?.Invoke(resp);
        }
        catch (ApiException ex) { ErrorMessage = ex.Message; }
        catch (Exception ex) { ErrorMessage = "Не удалось подключиться к серверу: " + ex.Message; }
        finally { IsBusy = false; }
    }

    public async Task TryAutoLoginAsync()
    {
        if (await api.TryAutoLoginAsync() && api.CurrentUser is { } user)
            LoginSucceeded?.Invoke(new LoginResponse(api.AccessToken ?? "", api.RefreshToken ?? "", 0, user));
    }
}

// ------------------------------- Оболочка приложения -------------------------------
public partial class MainViewModel : ViewModelBase
{
    private readonly ApiClient _api;
    private readonly NotificationService _notifications;
    private readonly Dictionary<string, ViewModelBase> _pages = new();

    public MainViewModel(ApiClient api, NotificationService notifications, UserDto user)
    {
        _api = api;
        _notifications = notifications;
        User = user;
        BuildMenu();
        Navigate(Menu[0]);
        _ = LoadPhotoAsync();
    }

    public UserDto User { get; }
    public NotificationService Notifications => _notifications;
    public ObservableCollection<MenuItemViewModel> Menu { get; } = [];
    public string Initials => $"{User.FirstName.FirstOrDefault()}{User.LastName.FirstOrDefault()}";

    [ObservableProperty] private Bitmap? _userPhoto;
    [ObservableProperty] private bool _isSidebarCollapsed;
    [ObservableProperty] private ViewModelBase? _currentPage;
    [ObservableProperty] private string _pageTitle = "Главная";

    public event Action? LogoutRequested;

    private void BuildMenu()
    {
        MenuItemViewModel Item(string key, string title, string icon, params (string Key, string Title)[] children)
        {
            var item = new MenuItemViewModel(key, title, icon) { Navigate = Navigate };
            foreach (var (k, t) in children)
            {
                var child = new MenuItemViewModel(k, t, "") { Navigate = Navigate };
                item.Children.Add(child);
            }
            Menu.Add(item);
            return item;
        }

        Item("home", "Главная", "⌂");
        Item("monitor", "Монитор ТА", "◉");
        Item("reports", "Детальные отчёты", "▤", ("reports-sales", "Продажи"), ("reports-products", "Товары"), ("reports-services", "Обслуживание"));
        Item("tmc", "Учёт ТМЦ", "▣", ("tmc-stock", "Остатки"), ("tmc-movements", "Движения"));
        Item("admin", "Администрирование", "⚙", ("admin-machines", "Торговые автоматы"), ("admin-companies", "Компании"),
            ("admin-users", "Пользователи"), ("admin-modems", "Модемы"), ("admin-extra", "Дополнительные"));
    }

    private void Navigate(MenuItemViewModel item)
    {
        foreach (var m in Menu) SetSelected(m, item);
        PageTitle = item.Title;
        CurrentPage = GetPage(item.Key);
    }

    private static void SetSelected(MenuItemViewModel menu, MenuItemViewModel selected)
    {
        menu.IsSelected = menu == selected;
        foreach (var c in menu.Children)
        {
            c.IsSelected = c == selected;
            if (c == selected) menu.IsExpanded = true;
        }
    }

    private ViewModelBase GetPage(string key)
    {
        var pageKey = key.Split('-')[0] switch
        {
            "reports" => "reports",
            "tmc" => "tmc",
            _ => key
        };
        if (!_pages.TryGetValue(pageKey, out var page))
        {
            page = pageKey switch
            {
                "home" => new HomeViewModel(_api, _notifications).Init(),
                "monitor" => new MonitorViewModel(_api, _notifications),
                "reports" => new ReportsViewModel(_api),
                "tmc" => new TmcViewModel(_api),
                "admin-machines" => new MachinesViewModel(_api, _notifications),
                "admin-companies" => new CompaniesViewModel(_api),
                "admin-users" => new UsersViewModel(_api),
                "admin-modems" => new ModemsViewModel(_api),
                "admin-extra" => new ExtraViewModel(_api),
                _ => new HomeViewModel(_api, _notifications)
            };
            _pages[pageKey] = page;
        }
        switch (page)
        {
            case ReportsViewModel r: r.SelectedTab = key == "reports-products" ? 1 : key == "reports-services" ? 2 : 0; break;
            case TmcViewModel t: t.SelectedTab = key == "tmc-movements" ? 1 : 0; break;
        }
        if (page is ILoadable loadable) _ = loadable.LoadAsync();
        return page;
    }

    [RelayCommand]
    private void ToggleSidebar()
    {
        IsSidebarCollapsed = !IsSidebarCollapsed;
        // В свёрнутом режиме внутренние пункты меню скрываются
        foreach (var m in Menu) m.IsExpanded = !IsSidebarCollapsed;
    }

    [RelayCommand]
    private void Logout() => LogoutRequested?.Invoke();

    private async Task LoadPhotoAsync()
    {
        if (string.IsNullOrWhiteSpace(User.PhotoUrl)) return;
        try
        {
            await using var stream = await _api.GetStreamAsync(User.PhotoUrl);
            var bitmap = new Bitmap(stream);
            Dispatcher.UIThread.Post(() => UserPhoto = bitmap);
        }
        catch { /* фото недоступно - показываются инициалы */ }
    }
}

public interface ILoadable
{
    Task LoadAsync();
}
