using System.Text.Json;
using Vending.Mobile.Models;
using Vending.Shared;

namespace Vending.Mobile.Services;

/// <summary>Оффлайн-режим: действия сохраняются локально и отправляются на сервер при появлении сети.</summary>
public class SyncService(ApiService api, LocalDb db)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public bool IsOnline => Connectivity.Current.NetworkAccess == NetworkAccess.Internet;
    public int PendingCount { get; private set; }
    public event Action<string>? StatusChanged;

    public async Task EnqueueAsync(string kind, int workOrderId, object payload)
    {
        await db.EnqueueAsync(new PendingAction
        {
            Kind = kind,
            WorkOrderId = workOrderId,
            Payload = JsonSerializer.Serialize(payload, Json)
        });
        PendingCount = (await db.GetPendingAsync()).Count;
        StatusChanged?.Invoke($"Действие сохранено оффлайн (в очереди: {PendingCount})");
    }

    /// <summary>Отправка накопленных действий на сервер. Возвращает количество обработанных.</summary>
    public async Task<int> SyncAsync()
    {
        if (!IsOnline)
        {
            ApiDiagnostics.Info("Mobile.Sync", "Sync deferred: device reports no internet access");
            StatusChanged?.Invoke("Нет сети - синхронизация отложена");
            return 0;
        }
        var pending = await db.GetPendingAsync();
        var done = 0;
        foreach (var action in pending)
        {
            try
            {
                switch (action.Kind)
                {
                    case "accept":
                        await api.AcceptOrderAsync(action.WorkOrderId);
                        break;
                    case "reject":
                        await api.RejectOrderAsync(action.WorkOrderId, action.Payload.Trim('"'));
                        break;
                    case "protocol":
                        var dto = JsonSerializer.Deserialize<ProtocolCreateDto>(action.Payload, Json)!;
                        var protocol = await api.SaveProtocolAsync(dto);
                        await SavePdfAsync(protocol, action.WorkOrderId);
                        break;
                    case "note":
                        var note = JsonSerializer.Deserialize<NoteCreateDto>(action.Payload, Json)!;
                        await api.CreateNoteAsync(note);
                        break;
                }
                await db.RemovePendingAsync(action);
                done++;
            }
            catch (ApiException ex) when (ex.StatusCode is 400 or 409)
            {
                // Действие уже неактуально (например, протокол создан ранее) - удаляем из очереди
                await db.RemovePendingAsync(action);
            }
            catch (Exception ex)
            {
                ApiDiagnostics.Info("Mobile.Sync", $"Queued action sync stopped kind={action.Kind} exception={ex.GetType().Name}; pending actions remain queued");
                StatusChanged?.Invoke("Ошибка синхронизации: " + ex.Message);
                break;
            }
        }
        PendingCount = (await db.GetPendingAsync()).Count;
        StatusChanged?.Invoke(done > 0 ? $"Синхронизировано действий: {done}" : "Нет действий для синхронизации");
        return done;
    }

    /// <summary>Сохранение PDF-протокола в локальное хранилище устройства.</summary>
    public async Task<string> SavePdfAsync(ProtocolDto protocol, int workOrderId)
    {
        var folder = Path.Combine(FileSystem.AppDataDirectory, "protocols");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"protocol_{protocol.ProtocolId}_{workOrderId}.pdf");
        var bytes = await api.DownloadProtocolPdfAsync(protocol.ProtocolId);
        await File.WriteAllBytesAsync(path, bytes);
        await db.SaveProtocolAsync(new LocalProtocol
        {
            ServerId = protocol.ProtocolId, WorkOrderId = workOrderId, Number = protocol.WorkOrderNumber,
            MachineName = protocol.MachineName, InspectedAt = protocol.InspectedAt, PdfPath = path,
            ChecklistJson = JsonSerializer.Serialize(protocol.Checklist, Json)
        });
        return path;
    }
}
