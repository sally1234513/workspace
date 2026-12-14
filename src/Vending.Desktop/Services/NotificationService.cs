using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Vending.Shared;

namespace Vending.Desktop.Services;

public partial class ToastViewModel : ObservableObject
{
    public ToastViewModel(string level, string title, string message, int? machineId = null)
    {
        Level = level; Title = title; Message = message; MachineId = machineId;
        CreatedAt = DateTime.Now;
    }

    public string Level { get; }
    public string Title { get; }
    public string Message { get; }
    public int? MachineId { get; }
    public DateTime CreatedAt { get; }

    public string Icon => Level switch { "critical" => "⚠", "warning" => "⚠", _ => "✓" };
    public string Background => Level switch { "critical" => "#DC2626", "warning" => "#F59E0B", _ => "#2563EB" };
    public bool RequiresAck => Level == "critical";
    public int Seconds => Level switch { "critical" => 10, "warning" => 7, _ => 5 };
    public string LevelName => Level switch { "critical" => "Критическая ошибка", "warning" => "Предупреждение", _ => "Информация" };

    public Action<ToastViewModel>? OnClose { get; set; }

    [RelayCommand]
    private void Close() => OnClose?.Invoke(this);

    [RelayCommand]
    private void Ack() => OnClose?.Invoke(this);
}

/// <summary>
/// Система push-уведомлений: очередь с приоритетом (критические > предупреждения > информационные),
/// последовательное отображение, автоматическое закрытие по таймеру, журнал и отправка на сервер.
/// </summary>
public class NotificationService(ApiClient api)
{
    private readonly List<ToastViewModel> _queue = [];
    private bool _processing;
    private readonly string _logFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VendingDesktop", "notifications.log");

    public ObservableCollection<ToastViewModel> Active { get; } = [];
    public ObservableCollection<ToastViewModel> History { get; } = [];

    private static int Priority(string level) => level switch { "critical" => 3, "warning" => 2, _ => 1 };

    public void Push(string level, string title, string message, int? machineId = null)
    {
        var toast = new ToastViewModel(level, title, message, machineId);
        Log(toast);
        _ = SendToServerAsync(toast);
        Dispatcher.UIThread.Post(() =>
        {
            var idx = _queue.FindIndex(t => Priority(t.Level) < Priority(level));
            if (idx < 0) _queue.Add(toast); else _queue.Insert(idx, toast);
            _ = ProcessQueueAsync();
        });
    }

    private async Task ProcessQueueAsync()
    {
        if (_processing) return;
        _processing = true;
        try
        {
            while (_queue.Count > 0)
            {
                var t = _queue[0];
                _queue.RemoveAt(0);
                t.OnClose = Remove;
                Active.Add(t);
                _ = AutoCloseAsync(t);
                // Следующее уведомление показывается только после закрытия текущего
                while (Active.Contains(t)) await Task.Delay(150);
                await Task.Delay(500);
            }
        }
        finally { _processing = false; }
    }

    private async Task AutoCloseAsync(ToastViewModel t)
    {
        await Task.Delay(t.Seconds * 1000);
        Remove(t);
    }

    private void Remove(ToastViewModel t) => Dispatcher.UIThread.Post(() => Active.Remove(t));

    /// <summary>Очистить очередь и закрыть показанные уведомления.</summary>
    public void Clear() => Dispatcher.UIThread.Post(() =>
    {
        _queue.Clear();
        Active.Clear();
    });

    private void Log(ToastViewModel t)
    {
        Dispatcher.UIThread.Post(() =>
        {
            History.Insert(0, t);
            if (History.Count > 200) History.RemoveAt(History.Count - 1);
        });
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_logFile)!);
            File.AppendAllText(_logFile,
                $"[{t.CreatedAt:dd.MM.yyyy HH:mm:ss}] [{t.Level}] {t.Title}: {t.Message}{(t.MachineId is null ? "" : $" (ТА #{t.MachineId})")}{Environment.NewLine}");
        }
        catch { /* ignore */ }
    }

    private async Task SendToServerAsync(ToastViewModel t)
    {
        try { await api.SendNotificationAsync(new NotificationCreateDto(t.MachineId, t.Level, t.Title, t.Message)); }
        catch { /* сервер недоступен - уведомление остаётся в локальном журнале */ }
    }
}
