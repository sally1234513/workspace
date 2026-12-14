using Avalonia.Controls;
using Avalonia.Interactivity;
using Vending.Desktop.Services;
using Vending.Desktop.ViewModels;

namespace Vending.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainViewModel vm) vm.LogoutRequested += OnLogoutRequested;
        };
    }

    private void OnToggleSidebar(object? sender, RoutedEventArgs e) =>
        (DataContext as MainViewModel)?.ToggleSidebarCommand.Execute(null);

    private void OnProfileMenuClick(object? sender, RoutedEventArgs e) => ProfilePopup.IsOpen = !ProfilePopup.IsOpen;

    private async void OnProfileClick(object? sender, RoutedEventArgs e)
    {
        ProfilePopup.IsOpen = false;
        if (DataContext is not MainViewModel vm) return;
        var profile = new ProfileViewModel(AppServices.Api, vm.User);
        await profile.InitAsync();
        var window = new ProfileWindow { DataContext = profile };
        await window.ShowDialog(this);
    }

    private void OnLogoutClick(object? sender, RoutedEventArgs e)
    {
        ProfilePopup.IsOpen = false;
        (DataContext as MainViewModel)?.LogoutCommand.Execute(null);
    }

    private async void OnLogoutRequested()
    {
        await AppServices.Api.LogoutAsync();
        var login = new LoginWindow { DataContext = AppServices.CreateLogin() };
        if (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = login;
        login.Show();
        Close();
    }
}
