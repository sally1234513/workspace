using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Vending.Mobile.Models;
using Vending.Mobile.Services;
using Vending.Shared;

namespace Vending.Mobile.ViewModels;

public partial class ChecklistItem(string label) : ObservableObject
{
    public string Label { get; } = label;
    [ObservableProperty] private string _value = "";
    [ObservableProperty] private bool _isDone;
}

/// <summary>Протокол осмотра: состав чек-листа зависит от типа обслуживания.</summary>
[QueryProperty(nameof(OrderId), "id")]
public partial class ProtocolViewModel(ApiService api, LocalDb db, SyncService sync) : BaseViewModel
{
    public ObservableCollection<ChecklistItem> Items { get; } = [];
    public ObservableCollection<string> Photos { get; } = [];

    [ObservableProperty] private int _orderId;
    [ObservableProperty] private WorkOrderDto? _order;
    [ObservableProperty] private bool _isEmergency;
    [ObservableProperty] private string _location = "";
    [ObservableProperty] private string _modelName = "";
    [ObservableProperty] private string _engineerName = "";
    [ObservableProperty] private string _inspectionDate = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
    [ObservableProperty] private string _counterText = "";
    [ObservableProperty] private string _signature = "";

    partial void OnOrderIdChanged(int value) => _ = LoadAsync();

    public async Task LoadAsync()
    {
        var local = await db.GetOrderAsync(OrderId);
        if (local is null) return;
        Order = local.ToDto();
        IsEmergency = local.TypeCode == "emergency";
        Location = local.Location;
        ModelName = local.MachineModel;
        EngineerName = api.CurrentUser?.FullName ?? "";
        Items.Clear();
        var labels = IsEmergency
            ? new[]
            {
                "Детализированное описание аварийной ситуации",
                "Анализ возможных причин поломки",
                "Список выполненных срочных мер по устранению неисправности",
                "Рекомендации по предотвращению повторных аварий",
                "Инструкции по дальнейшей эксплуатации до планового ремонта"
            }
            : new[]
            {
                "Проверка общего состояния оборудования",
                "Оценка уровня износа основных компонентов",
                "Замеры и ввод рабочих параметров (давление, температура)",
                "Проведение профилактических мероприятий (смазка, замена фильтров, чистка)"
            };
        foreach (var l in labels) Items.Add(new ChecklistItem(l));
    }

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
            Photos.Add(photo.FileName);
            Message = $"Фото добавлено ({Photos.Count})";
        }
        catch (Exception ex) { Message = "Не удалось сделать фото: " + ex.Message; }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (Order is null) return;
        if (Items.Any(i => !i.IsDone && string.IsNullOrWhiteSpace(i.Value)))
        {
            Message = "Заполните все пункты чек-листа (отметьте выполнение или введите результат)";
            return;
        }
        int? counter = null;
        if (!IsEmergency)
        {
            if (!int.TryParse(CounterText, out var c) || c is < 0 or > 65000)
            {
                Message = "Введите показания счётчика - целое число от 0 до 65000";
                return;
            }
            counter = c;
            if (Photos.Count < 4)
            {
                Message = $"Для планового ТО необходимо не менее 4 фотографий (сейчас: {Photos.Count})";
                return;
            }
        }

        var checklist = Items.ToDictionary(i => i.Label, i => (i.IsDone ? "Выполнено. " : "") + i.Value.Trim());
        var dto = new ProtocolCreateDto(OrderId, DateTime.Now, checklist, counter, Photos.ToList(), string.IsNullOrWhiteSpace(Signature) ? null : Signature);

        if (sync.IsOnline)
        {
            await RunAsync(this, async () =>
            {
                var protocol = await api.SaveProtocolAsync(dto);
                var path = await sync.SavePdfAsync(protocol, OrderId);
                await UpdateLocalAsync();
                Message = $"Протокол сохранён в БД. PDF: {path}";
            });
        }
        else
        {
            await sync.EnqueueAsync("protocol", OrderId, dto);
            await UpdateLocalAsync();
            Message = "Протокол сохранён оффлайн и будет отправлен при появлении сети.";
        }
    }

    private async Task UpdateLocalAsync()
    {
        var local = await db.GetOrderAsync(OrderId);
        if (local is null) return;
        local.StatusCode = "closed";
        local.StatusName = "Закрыта";
        local.ClosedAt = DateTime.Now;
        await db.SaveOrdersAsync([local]);
        Order = local.ToDto();
    }
}
