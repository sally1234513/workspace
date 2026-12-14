using Vending.Mobile.ViewModels;

namespace Vending.Mobile.Views;

public partial class ProtocolPage : ContentPage
{
    private readonly ProtocolViewModel _vm;

    public ProtocolPage(ProtocolViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _vm.LoadAsync();
    }
}
