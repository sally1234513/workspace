using Vending.Mobile.Services;
using Vending.Mobile.Views;

namespace Vending.Mobile;

public partial class App : Application
{
    private readonly ApiService _api;

    public App(ApiService api)
    {
        InitializeComponent();
        _api = api;
        MainPage = new ContentPage
        {
            BackgroundColor = Color.FromArgb("#2563EB"),
            Content = new VerticalStackLayout
            {
                VerticalOptions = LayoutOptions.Center,
                Spacing = 16,
                Children =
                {
                    new Label { Text = "ServiceEngineer", FontSize = 28, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalOptions = LayoutOptions.Center },
                    new ActivityIndicator { IsRunning = true, Color = Colors.White }
                }
            }
        };
        _ = InitAsync();
    }

    private async Task InitAsync()
    {
        // Автоматический вход по сохранённому токену сессии
        if (await _api.RestoreSessionAsync()) SetShell(); else SetLogin();
    }

    public void SetLogin() => MainPage = ServiceHelper.Get<LoginPage>();

    public void SetShell() => MainPage = ServiceHelper.Get<AppShell>();
}
