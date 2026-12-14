using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Vending.Desktop.Views;

public partial class ProfileWindow : Window
{
    public ProfileWindow() => InitializeComponent();
    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
