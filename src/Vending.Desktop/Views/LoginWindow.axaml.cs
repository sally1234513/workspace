using Avalonia.Controls;
using Avalonia.Interactivity;
using Vending.Desktop.Services;
using Vending.Desktop.ViewModels;

namespace Vending.Desktop.Views;

public partial class LoginWindow : Window
{
    public LoginWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Opened += async (_, _) =>
        {
            if (DataContext is LoginViewModel vm) await vm.TryAutoLoginAsync();
        };
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is LoginViewModel vm) vm.LoginSucceeded += OnLoginSucceeded;
    }

    private void OnLoginSucceeded(Vending.Shared.LoginResponse resp)
    {
        var main = new MainWindow { DataContext = AppServices.CreateMain(resp) };
        AppServices.MainWindow = main;
        if (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = main;
        main.Show();
        Close();
    }
}
