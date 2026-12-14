namespace Vending.Mobile.Services;

/// <summary>Доступ к DI-контейнеру из мест, где инъекция недоступна (App, навигация).</summary>
public static class ServiceHelper
{
    public static IServiceProvider Services { get; set; } = null!;
    public static T Get<T>() where T : notnull => Services.GetRequiredService<T>();
}
