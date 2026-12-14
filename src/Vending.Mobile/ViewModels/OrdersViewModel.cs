using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Vending.Mobile.Models;
using Vending.Mobile.Services;
using Vending.Shared;

namespace Vending.Mobile.ViewModels;

public partial class OrdersViewModel(ApiService api, LocalDb db, SyncService sync) : BaseViewModel
{
    private List<WorkOrderDto> _all = [];
    public ObservableCollection<WorkOrderDto> Orders { get; } = [];
    public List<string> Filters { get; } = ["Все", "Новые", "В работе", "Закрытые", "Отменённые"];

    [ObservableProperty] private string _filter = "Все";

    public async Task LoadAsync() => await RunAsync(this, async () =>
    {
        if (sync.IsOnline && api.CurrentUser is not null)
        {
            _all = await api.GetOrdersAsync(api.CurrentUser.UserId);
            await db.SaveOrdersAsync(_all.Select(LocalOrder.From));
        }
        else
        {
            _all = (await db.GetOrdersAsync()).Select(o => o.ToDto()).ToList();
        }
        Apply();
    });

    partial void OnFilterChanged(string value) => Apply();

    private void Apply()
    {
        var code = Filter switch { "Новые" => "new", "В работе" => "in_progress", "Закрытые" => "closed", "Отменённые" => "cancelled", _ => "" };
        Orders.Clear();
        foreach (var o in _all.Where(o => code == "" || o.StatusCode == code).OrderBy(o => o.ScheduledDate).ThenBy(o => o.StartHour))
            Orders.Add(o);
    }

    [RelayCommand]
    private Task RefreshAsync() => LoadAsync();

    [RelayCommand]
    private static async Task OpenOrderAsync(WorkOrderDto order) =>
        await Shell.Current.GoToAsync($"orderdetail?id={order.WorkOrderId}");
}
