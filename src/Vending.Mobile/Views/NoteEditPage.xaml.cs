using Vending.Mobile.ViewModels;

namespace Vending.Mobile.Views;

public partial class NoteEditPage : ContentPage
{
    private readonly NoteEditViewModel _vm;

    public NoteEditPage(NoteEditViewModel vm)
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
