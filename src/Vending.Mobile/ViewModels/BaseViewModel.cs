using CommunityToolkit.Mvvm.ComponentModel;
using Vending.Mobile.Services;

namespace Vending.Mobile.ViewModels;

public partial class BaseViewModel : ObservableObject
{
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string? _message;

    protected static async Task RunAsync(BaseViewModel vm, Func<Task> action, string? successMessage = null)
    {
        if (vm.IsBusy) return;
        vm.IsBusy = true;
        vm.Message = null;
        try
        {
            await action();
            if (successMessage is not null) vm.Message = successMessage;
        }
        catch (ApiException ex) { vm.Message = ex.Message; }
        catch (Exception ex) { vm.Message = "Ошибка: " + ex.Message; }
        finally { vm.IsBusy = false; }
    }
}
