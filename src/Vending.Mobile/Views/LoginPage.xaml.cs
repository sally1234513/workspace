using Vending.Mobile.ViewModels;

namespace Vending.Mobile.Views;

public partial class LoginPage : ContentPage
{
    private readonly LoginViewModel _vm;

    public LoginPage(LoginViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _vm.LoginSucceeded += () => MainThread.BeginInvokeOnMainThread(() =>
        {
            if (Application.Current is App app) app.SetShell();
        });
    }
}
