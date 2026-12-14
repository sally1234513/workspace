using SQLite;
using Vending.Mobile.Models;

namespace Vending.Mobile.Services;

/// <summary>Локальная база данных SQLite (аналог Room для C#-стека: sqlite-net-pcl).</summary>
public class LocalDb
{
    private readonly SQLiteAsyncConnection _db;
    public string DbPath { get; }

    public LocalDb()
    {
        DbPath = Path.Combine(FileSystem.AppDataDirectory, "engineer.db3");
        _db = new SQLiteAsyncConnection(DbPath);
        _db.CreateTableAsync<LocalOrder>().Wait();
        _db.CreateTableAsync<LocalNote>().Wait();
        _db.CreateTableAsync<PendingAction>().Wait();
        _db.CreateTableAsync<LocalProtocol>().Wait();
    }

    public Task<List<LocalOrder>> GetOrdersAsync() => _db.Table<LocalOrder>().OrderBy(o => o.ScheduledDate).ThenBy(o => o.StartHour).ToListAsync();
    public Task<LocalOrder?> GetOrderAsync(int id) => _db.Table<LocalOrder>().FirstOrDefaultAsync(o => o.WorkOrderId == id);
    public async Task SaveOrdersAsync(IEnumerable<LocalOrder> orders)
    {
        foreach (var o in orders) await _db.InsertOrReplaceAsync(o);
    }

    public Task<List<LocalNote>> GetNotesAsync() => _db.Table<LocalNote>().OrderByDescending(n => n.UpdatedAt).ToListAsync();
    public Task<int> SaveNoteAsync(LocalNote note) => _db.InsertOrReplaceAsync(note);

    public Task<List<PendingAction>> GetPendingAsync() => _db.Table<PendingAction>().OrderBy(a => a.Id).ToListAsync();
    public Task EnqueueAsync(PendingAction action) => _db.InsertAsync(action);
    public Task RemovePendingAsync(PendingAction action) => _db.DeleteAsync(action);

    public Task<List<LocalProtocol>> GetProtocolsAsync() => _db.Table<LocalProtocol>().OrderByDescending(p => p.InspectedAt).ToListAsync();
    public Task<int> SaveProtocolAsync(LocalProtocol protocol) => _db.InsertOrReplaceAsync(protocol);
}
