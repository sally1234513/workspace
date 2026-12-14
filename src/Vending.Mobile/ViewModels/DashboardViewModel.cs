using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Vending.Mobile.Models;
using Vending.Mobile.Services;
using Vending.Shared;

namespace Vending.Mobile.ViewModels;

public partial class DashboardViewModel(ApiService api, LocalDb db, SyncService sync) : BaseViewModel
{
    [ObservableProperty] private string _greeting = "";
    [ObservableProperty] private bool _isOnline = true;
    [ObservableProperty] private int _pendingCount;

    public ObservableCollection<WorkOrderDto> Orders { get; } = [];

    public async Task LoadAsync()
    {
        Greeting = api.CurrentUser is { } u ? $"Здравствуйте, {u.FirstName}!" : "Здравствуйте!";
        IsOnline = sync.IsOnline;
        PendingCount = (await db.GetPendingAsync()).Count;
        await RunAsync(this, async () =>
        {
            List<WorkOrderDto> orders;
            if (sync.IsOnline && api.CurrentUser is not null)
            {
                orders = await api.GetOrdersAsync(api.CurrentUser.UserId);
                await db.SaveOrdersAsync(orders.Select(LocalOrder.From));
            }
            else
            {
                orders = (await db.GetOrdersAsync()).Select(o => o.ToDto()).ToList();
            }
            // Карточки назначенных нарядов отсортированы по дате
            Orders.Clear();
            foreach (var o in orders.Where(o => o.StatusCode is "new" or "in_progress").OrderBy(o => o.ScheduledDate).ThenBy(o => o.StartHour))
                Orders.Add(o);
        });
    }

    [RelayCommand]
    private Task RefreshAsync() => LoadAsync();

    [RelayCommand]
    private static async Task OpenOrderAsync(WorkOrderDto order) =>
        await Shell.Current.GoToAsync($"orderdetail?id={order.WorkOrderId}");

    [RelayCommand]
    private async Task TakePhotoAsync()
    {
        try
        {
            var photo = await MediaPicker.Default.CapturePhotoAsync();
            if (photo is null) return;
            var folder = Path.Combine(FileSystem.AppDataDirectory, "photos");
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, photo.FileName);
            await using var stream = await photo.OpenReadAsync();
            await using var file = File.Create(path);
            await stream.CopyToAsync(file);
            Message = $"Фото сохранено: {photo.FileName}";
        }
        catch (Exception ex) { Message = "Не удалось сделать фото: " + ex.Message; }
    }

    [RelayCommand]
    private async Task RecordVideoAsync()
    {
        try
        {
            var video = await MediaPicker.Default.CaptureVideoAsync();
            if (video is null) return;
            var folder = Path.Combine(FileSystem.AppDataDirectory, "video");
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, video.FileName);
            await using var stream = await video.OpenReadAsync();
            await using var file = File.Create(path);
            await stream.CopyToAsync(file);
            Message = $"Видео сохранено: {video.FileName}";
        }
        catch (Exception ex) { Message = "Не удалось записать видео: " + ex.Message; }
    }

    [RelayCommand]
    private static async Task NewNoteAsync() => await Shell.Current.GoToAsync("noteedit");

    [RelayCommand]
    private static async Task OpenReportsAsync() => await Shell.Current.GoToAsync("//reports");
}
