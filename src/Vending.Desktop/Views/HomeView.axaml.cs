using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Markup.Xaml.Templates;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Vending.Desktop.ViewModels;

namespace Vending.Desktop.Views;

/// <summary>Возвращает шаблон содержимого плитки по её ключу.</summary>
public class TileTemplateConverter : IValueConverter
{
    public static readonly Dictionary<string, DataTemplate> Registry = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string key && Registry.TryGetValue(key, out var template) ? template : null;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public partial class HomeView : UserControl
{
    private TileViewModel? _dragTile;
    private Point _dragStart;

    public HomeView()
    {
        InitializeComponent();
        TileTemplateConverter.Registry["efficiency"] = (DataTemplate)Resources["EfficiencyContent"];
        TileTemplateConverter.Registry["status"] = (DataTemplate)Resources["StatusContent"];
        TileTemplateConverter.Registry["summary"] = (DataTemplate)Resources["SummaryContent"];
        TileTemplateConverter.Registry["dynamics"] = (DataTemplate)Resources["DynamicsContent"];
        TileTemplateConverter.Registry["news"] = (DataTemplate)Resources["NewsContent"];
    }

    private static TileViewModel? FindTile(Visual? visual)
    {
        while (visual is not null)
        {
            if (visual is Border { DataContext: TileViewModel tile } border && border.Classes.Contains("tile")) return tile;
            visual = visual.GetVisualParent();
        }
        return null;
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _dragTile = null;
        if (e.Source is Visual v && v.GetVisualAncestors().OfType<Button>().Any()) return;
        _dragTile = FindTile(e.Source as Visual);
        _dragStart = e.GetPosition(this);
    }

    private async void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragTile is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var pos = e.GetPosition(this);
        if (Math.Abs(pos.X - _dragStart.X) + Math.Abs(pos.Y - _dragStart.Y) < 8) return;
        var tile = _dragTile;
        _dragTile = null;
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText(tile.Key));
        await DragDrop.DoDragDropAsync(e, data, DragDropEffects.Move);
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = DragDropEffects.Move;
        e.Handled = true;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        var from = e.DataTransfer.TryGetText();
        var to = FindTile(e.Source as Visual);
        if (from is not null && to is not null && DataContext is HomeViewModel vm) vm.MoveTile(from, to.Key);
        e.Handled = true;
    }
}
