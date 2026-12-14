using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Vending.Mobile.Services;

namespace Vending.Mobile.ViewModels;

public partial class LoginViewModel(ApiService api) : BaseViewModel
{
    [ObservableProperty] private string _login = "engineer1@vendset.ru";
    [ObservableProperty] private string _password = "";
    [ObservableProperty] private string _serverUrl = api.BaseUrl;
    [ObservableProperty] private string? _errorMessage;

    public event Action? LoginSucceeded;

    [RelayCommand]
    private async Task SignInAsync()
    {
        ErrorMessage = null;
        if (string.IsNullOrWhiteSpace(Login) || string.IsNullOrWhiteSpace(Password))
        {
            ErrorMessage = "Введите логин и пароль";
            return;
        }
        IsBusy = true;
        try
        {
            api.SetBaseUrl(ServerUrl);
            await api.LoginAsync(Login.Trim(), Password);
            LoginSucceeded?.Invoke();
        }
        catch (ApiException ex) { ErrorMessage = ex.Message; }
        catch (Exception ex) { ErrorMessage = "Не удалось подключиться к серверу: " + ex.Message; }
        finally { IsBusy = false; }
    }
}
