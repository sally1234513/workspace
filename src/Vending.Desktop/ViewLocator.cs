using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Vending.Desktop.ViewModels;

namespace Vending.Desktop;

/// <summary>Сопоставление ViewModel -> View по имени класса.</summary>
public class ViewLocator : IDataTemplate
{
    public Control? Build(object? param)
    {
        if (param is null) return null;
        var name = param.GetType().FullName!.Replace("ViewModels", "Views").Replace("ViewModel", "View");
        var type = Type.GetType(name);
        return type is null ? new TextBlock { Text = "Не найдено представление: " + name } : (Control)Activator.CreateInstance(type)!;
    }

    public bool Match(object? data) => data is ViewModelBase;
}
