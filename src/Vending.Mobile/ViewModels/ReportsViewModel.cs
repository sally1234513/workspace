using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Vending.Mobile.Models;
using Vending.Mobile.Services;
using Vending.Shared;

namespace Vending.Mobile.ViewModels;

public partial class ReportsViewModel(ApiService api, LocalDb db, SyncService sync) : BaseViewModel
{
    public ObservableCollection<LocalProtocol> Protocols { get; } = [];

    public async Task LoadAsync() => await RunAsync(this, async () =>
    {
        if (sync.IsOnline)
        {
            try
            {
                // Протоколы, созданные на других устройствах, подгружаются с сервера
                foreach (var p in await api.GetProtocolsAsync())
                    if ((await db.GetProtocolsAsync()).All(x => x.ServerId != p.ProtocolId))
                        await db.SaveProtocolAsync(new LocalProtocol
                        {
                            ServerId = p.ProtocolId, WorkOrderId = p.WorkOrderId, Number = p.WorkOrderNumber,
                            MachineName = p.MachineName, InspectedAt = p.InspectedAt, PdfPath = "", ChecklistJson = "{}"
                        });
            }
            catch { /* оффлайн */ }
        }
        Protocols.Clear();
        foreach (var p in await db.GetProtocolsAsync()) Protocols.Add(p);
    });

    [RelayCommand]
    private async Task OpenPdfAsync(LocalProtocol protocol)
    {
        if (string.IsNullOrEmpty(protocol.PdfPath) || !File.Exists(protocol.PdfPath))
        {
            Message = "PDF-файл не найден на устройстве";
            return;
        }
        try { await Launcher.Default.OpenAsync(new OpenFileRequest("Протокол", new ReadOnlyFile(protocol.PdfPath))); }
        catch (Exception ex) { Message = "Не удалось открыть PDF: " + ex.Message; }
    }
}

public partial class ProfileViewModel(ApiService api, SyncService sync) : BaseViewModel
{
    [ObservableProperty] private bool _isDarkTheme;
    [ObservableProperty] private string _syncStatus = "";
    [ObservableProperty] private int _pending;

    public UserDto? User => api.CurrentUser;
    public string FullName => User?.FullName ?? "";
    public string Role => User?.RoleName ?? "";
    public string Email => User?.Email ?? "";
    public string Phone => User?.Phone ?? "";
    public string TabNumber => User?.EmployeeNumber ?? "";
    public string Company => User?.CompanyName ?? "";
    public string ServerUrl => api.BaseUrl;

    public void Load()
    {
        IsDarkTheme = Preferences.Get("dark_theme", false);
        Application.Current!.UserAppTheme = IsDarkTheme ? AppTheme.Dark : AppTheme.Light;
        Pending = sync.PendingCount;
        sync.StatusChanged += s => SyncStatus = s;
        OnPropertyChanged(nameof(FullName));
        OnPropertyChanged(nameof(Role));
        OnPropertyChanged(nameof(Email));
        OnPropertyChanged(nameof(Phone));
        OnPropertyChanged(nameof(TabNumber));
        OnPropertyChanged(nameof(Company));
    }

    partial void OnIsDarkThemeChanged(bool value)
    {
        Preferences.Set("dark_theme", value);
        if (Application.Current is not null) Application.Current.UserAppTheme = value ? AppTheme.Dark : AppTheme.Light;
    }

    [RelayCommand]
    private async Task SyncAsync()
    {
        await RunAsync(this, async () =>
        {
            await sync.SyncAsync();
            Pending = sync.PendingCount;
            SyncStatus = sync.IsOnline ? "Синхронизация завершена" : "Нет сети";
        });
    }

    [RelayCommand]
    private async Task LogoutAsync()
    {
        await api.LogoutAsync();
        if (Application.Current is App app) app.SetLogin();
    }
}
