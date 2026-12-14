using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Vending.Desktop.Services;
using Vending.Desktop.ViewModels;
using Vending.Desktop.Views;

namespace Vending.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var login = new LoginWindow { DataContext = AppServices.CreateLogin() };
            desktop.MainWindow = login;
            login.Show();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
