using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Vending.Mobile.Models;
using Vending.Mobile.Services;
using Vending.Shared;

namespace Vending.Mobile.ViewModels;

public record FieldItem(string Label, string Value);

[QueryProperty(nameof(OrderId), "id")]
public partial class OrderDetailViewModel(ApiService api, LocalDb db, SyncService sync) : BaseViewModel
{
    [ObservableProperty] private int _orderId;
    [ObservableProperty] private WorkOrderDto? _order;
    [ObservableProperty] private MachineDto? _machine;
    [ObservableProperty] private bool _canAccept;
    [ObservableProperty] private bool _canOpenProtocol;
    public ObservableCollection<FieldItem> MachineFields { get; } = [];

    partial void OnOrderIdChanged(int value) => _ = LoadAsync();

    public async Task LoadAsync()
    {
        var local = await db.GetOrderAsync(OrderId);
        if (local is null) { Message = "Наряд не найден"; return; }
        Order = local.ToDto();
        UpdateFlags();
        if (sync.IsOnline)
        {
            try
            {
                Machine = (await api.GetMachineAsync(local.MachineId)).Machine;
                MachineFields.Clear();
                if (Machine is { } m)
                {
                    MachineFields.Add(new FieldItem("Название", m.Name));
                    MachineFields.Add(new FieldItem("Модель", m.ModelName));
                    MachineFields.Add(new FieldItem("Фирма-изготовитель", m.ManufacturerName));
                    MachineFields.Add(new FieldItem("Страна производства", m.CountryName));
                    MachineFields.Add(new FieldItem("Тип аппарата", m.MachineTypeName));
                    MachineFields.Add(new FieldItem("Серийный номер", m.SerialNumber));
                    MachineFields.Add(new FieldItem("Инвентарный номер", m.InventoryNumber));
                    MachineFields.Add(new FieldItem("Адрес", m.LocationAddress));
                    MachineFields.Add(new FieldItem("Место установки", m.LocationPlace ?? "—"));
                    MachineFields.Add(new FieldItem("Статус", m.StatusName));
                    MachineFields.Add(new FieldItem("Дата изготовления", m.ManufactureDate.ToString("dd.MM.yyyy")));
                    MachineFields.Add(new FieldItem("Дата ввода в эксплуатацию", m.CommissionedDate.ToString("dd.MM.yyyy")));
                    MachineFields.Add(new FieldItem("Дата последней поверки", m.LastVerificationDate?.ToString("dd.MM.yyyy") ?? "—"));
                    MachineFields.Add(new FieldItem("Следующая поверка", m.NextVerificationDate?.ToString("dd.MM.yyyy") ?? "—"));
                    MachineFields.Add(new FieldItem("Ресурс / наработка", $"{m.ResourceHours?.ToString() ?? "—"} ч / {m.WorkedHours} ч"));
                    MachineFields.Add(new FieldItem("Следующее обслуживание", m.NextServiceDate?.ToString("dd.MM.yyyy") ?? "—"));
                    MachineFields.Add(new FieldItem("Время обслуживания", $"{m.ServiceDurationHours} ч"));
                    MachineFields.Add(new FieldItem("Дата инвентаризации", m.InventoryDate?.ToString("dd.MM.yyyy") ?? "—"));
                    MachineFields.Add(new FieldItem("Деньги на счету", $"{m.CashBalance:N2} ₽"));
                }
            }
            catch { /* оффлайн - данные из кэша */ }
        }
    }

    private void UpdateFlags()
    {
        CanAccept = Order?.StatusCode == "new";
        CanOpenProtocol = Order?.StatusCode == "in_progress";
    }

    private async Task UpdateLocalAsync(string code, string name, string? reason = null)
    {
        var local = await db.GetOrderAsync(OrderId);
        if (local is null) return;
        local.StatusCode = code;
        local.StatusName = name;
        if (reason is not null) local.RejectReason = reason;
        await db.SaveOrdersAsync([local]);
        Order = local.ToDto();
        UpdateFlags();
    }

    [RelayCommand]
    private async Task AcceptAsync()
    {
        if (sync.IsOnline)
        {
            await RunAsync(this, async () =>
            {
                Order = await api.AcceptOrderAsync(OrderId);
                await UpdateLocalAsync("in_progress", "В работе");
                Message = "Наряд принят. Доступен протокол осмотра.";
            });
        }
        else
        {
            await sync.EnqueueAsync("accept", OrderId, new { });
            await UpdateLocalAsync("in_progress", "В работе");
            Message = "Наряд принят (оффлайн). Будет синхронизировано при появлении сети.";
        }
    }

    [RelayCommand]
    private async Task RejectAsync()
    {
        var reason = await Shell.Current.DisplayPromptAsync("Отклонение наряда", "Укажите причину отказа", "Отклонить", "Отмена");
        if (string.IsNullOrWhiteSpace(reason)) return;
        if (sync.IsOnline)
        {
            await RunAsync(this, async () =>
            {
                Order = await api.RejectOrderAsync(OrderId, reason);
                await UpdateLocalAsync("cancelled", "Отменена", reason);
                Message = "Наряд отклонён. Статус: «Отменена» (сохранено в историю).";
            });
        }
        else
        {
            await sync.EnqueueAsync("reject", OrderId, reason);
            await UpdateLocalAsync("cancelled", "Отменена", reason);
            Message = "Наряд отклонён (оффлайн).";
        }
    }

    [RelayCommand]
    private async Task OpenProtocolAsync() => await Shell.Current.GoToAsync($"protocol?id={OrderId}");
}
