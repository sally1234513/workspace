using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Fonts;

namespace Vending.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        var ru = new CultureInfo("ru-RU");
        CultureInfo.DefaultThreadCurrentCulture = ru;
        CultureInfo.DefaultThreadCurrentUICulture = ru;
        Thread.CurrentThread.CurrentCulture = ru;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()   // шрифт Inter (встроенный, с поддержкой кириллицы)
            .LogToTrace();
    }
}
