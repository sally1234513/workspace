using CommunityToolkit.Maui;
using Vending.Mobile.Services;
using Vending.Mobile.ViewModels;
using Vending.Mobile.Views;

namespace Vending.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseMauiCommunityToolkit();

        // Сервисы (Clean Architecture: UI -> ViewModel -> Services -> API / локальная БД)
        builder.Services.AddSingleton<ApiService>();
        builder.Services.AddSingleton<LocalDb>();
        builder.Services.AddSingleton<SyncService>();

        // ViewModel
        builder.Services.AddTransient<LoginViewModel>();
        builder.Services.AddTransient<DashboardViewModel>();
        builder.Services.AddTransient<OrdersViewModel>();
        builder.Services.AddTransient<OrderDetailViewModel>();
        builder.Services.AddTransient<ProtocolViewModel>();
        builder.Services.AddTransient<NotesViewModel>();
        builder.Services.AddTransient<NoteEditViewModel>();
        builder.Services.AddTransient<ReportsViewModel>();
        builder.Services.AddTransient<ProfileViewModel>();

        // Страницы
        builder.Services.AddTransient<LoginPage>();
        builder.Services.AddTransient<DashboardPage>();
        builder.Services.AddTransient<OrdersPage>();
        builder.Services.AddTransient<OrderDetailPage>();
        builder.Services.AddTransient<ProtocolPage>();
        builder.Services.AddTransient<NotesPage>();
        builder.Services.AddTransient<NoteEditPage>();
        builder.Services.AddTransient<ReportsPage>();
        builder.Services.AddTransient<ProfilePage>();

        var app = builder.Build();
        ServiceHelper.Services = app.Services;
        return app;
    }
}
