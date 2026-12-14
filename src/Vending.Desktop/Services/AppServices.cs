using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Layout;
using Avalonia.Media;
using Vending.Desktop.ViewModels;
using Vending.Shared;

namespace Vending.Desktop.Services;

/// <summary>Простой сервис-локатор и вспомогательные диалоги.</summary>
public static class AppServices
{
    public static ApiClient Api { get; } = new();
    public static NotificationService Notifications { get; } = new(Api);
    public static Window? MainWindow { get; set; }

    public static LoginViewModel CreateLogin() => new(Api);
    public static MainViewModel CreateMain(LoginResponse resp) => new(Api, Notifications, resp.User);

    public static Task<bool> ConfirmAsync(string title, string message, string yes = "Да", string no = "Отмена") =>
        ShowDialogAsync(title, message, yes, no);

    public static Task InfoAsync(string title, string message) =>
        ShowDialogAsync(title, message, "ОК", null);

    private static async Task<bool> ShowDialogAsync(string title, string message, string yes, string? no)
    {
        if (MainWindow is null) return false;
        Window? dialog = null;
        var result = false;

        var yesBtn = new Button { Content = yes, Classes = { "primary" }, MinWidth = 90 };
        yesBtn.Click += (_, _) => { result = true; dialog?.Close(); };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        if (no is not null)
        {
            var noBtn = new Button { Content = no, MinWidth = 90 };
            noBtn.Click += (_, _) => dialog?.Close();
            buttons.Children.Add(noBtn);
        }
        buttons.Children.Add(yesBtn);

        dialog = new Window
        {
            Title = title,
            Width = 460,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            ShowInTaskbar = false,
            Content = new Border
            {
                Padding = new Thickness(22),
                Child = new StackPanel
                {
                    Spacing = 16,
                    Children =
                    {
                        new TextBlock { Text = title, Classes = { "h2" } },
                        new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 13.5 },
                        buttons
                    }
                }
            }
        };
        await dialog.ShowDialog(MainWindow);
        return result;
    }
}

// ------------------------------- Конвертеры ---------------------------------------
public class DateFormatConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var fmt = parameter as string ?? "dd.MM.yyyy";
        return value switch
        {
            DateTime dt => dt.ToString(fmt),
            DateTimeOffset dto => dto.ToString(fmt),
            _ => "—"
        };
    }
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public class MoneyConverter : IValueConverter
{
    private static readonly CultureInfo Ru = new("ru-RU");
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var suffix = parameter as string ?? " ₽";
        return value switch
        {
            decimal d => d.ToString("N2", Ru) + suffix,
            double d => d.ToString("N2", Ru) + suffix,
            int i => i.ToString("N0", Ru) + suffix,
            _ => "—"
        };
    }
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public class BoolToVisibilityConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var b = value is bool v && v;
        if (parameter as string == "invert") b = !b;
        return b ? true : false; // Avalonia: bool -> IsVisible
    }
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is bool b && b;
}

public class NullToVisibilityConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var hasValue = value is string s ? !string.IsNullOrWhiteSpace(s) : value is not null;
        if (parameter as string == "invert") hasValue = !hasValue;
        return hasValue;
    }
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public class CountToVisibilityConverter : IValueConverter
{
    /// <summary>true (видимо), если коллекция пуста (для сообщения «ничего не найдено»).</summary>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var empty = value is int i ? i == 0 : value is null;
        if (parameter as string == "invert") empty = !empty;
        return empty;
    }
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public class StringToBrushConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var s = value as string;
        if (string.IsNullOrWhiteSpace(s)) return Brushes.Gray;
        try { return new SolidColorBrush(Color.Parse(s)); } catch { return Brushes.Gray; }
    }
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public class BoolToBrushConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var ok = value is bool b && b;
        var colors = (parameter as string ?? "#16A34A|#DC2626").Split('|');
        return new SolidColorBrush(Color.Parse(ok ? colors[0] : colors[1]));
    }
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public class PercentWidthConverter : IValueConverter
{
    /// <summary>value (0..100) * parameter (макс. ширина) / 100.</summary>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var v = value switch { double d => d, decimal m => (double)m, int i => i, _ => 0.0 };
        var max = parameter is string s && double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) ? parsed : 100.0;
        return Math.Max(0, Math.Min(max, v * max / 100.0));
    }
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public class InverseBoolConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not bool b || !b;
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not bool b || !b;
}

public class ModemTextConverter : IValueConverter
{
    /// <summary>Модем: IMEI или -1, если модем не привязан.</summary>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string s && !string.IsNullOrWhiteSpace(s) ? s : "-1";
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public class OnlineTextConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is bool b && b ? "В сети" : "Нет связи";
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public class MovementTypeConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value as string switch
    {
        "in" => "Приход",
        "out" => "Расход",
        "writeoff" => "Списание",
        _ => value?.ToString() ?? ""
    };
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
