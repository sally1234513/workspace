using System.Globalization;

namespace Vending.Mobile.Converters;

public class NotConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not bool b || !b;
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not bool b || !b;
}

public class NotNullConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string s ? !string.IsNullOrWhiteSpace(s) : value is not null;
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public class StatusColorConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value as string switch
    {
        "new" => Color.FromArgb("#6B7280"),
        "in_progress" => Color.FromArgb("#2563EB"),
        "closed" => Color.FromArgb("#16A34A"),
        "cancelled" => Color.FromArgb("#DC2626"),
        "emergency" => Color.FromArgb("#DC2626"),
        "planned" => Color.FromArgb("#2563EB"),
        "monitoring" => Color.FromArgb("#6B7280"),
        _ => Color.FromArgb("#6B7280")
    };
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public class StatusTextConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value as string switch
    {
        "new" => "Новая",
        "in_progress" => "В работе",
        "closed" => "Закрыта",
        "cancelled" => "Отменена",
        "emergency" => "Авария",
        "planned" => "Плановое ТО",
        "monitoring" => "Мониторинг",
        _ => value?.ToString() ?? ""
    };
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
