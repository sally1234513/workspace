using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Vending.Mobile.Models;
using Vending.Mobile.Services;
using Vending.Shared;

namespace Vending.Mobile.ViewModels;

public partial class NotesViewModel(ApiService api, LocalDb db, SyncService sync) : BaseViewModel
{
    public ObservableCollection<LocalNote> Notes { get; } = [];

    public async Task LoadAsync() => await RunAsync(this, async () =>
    {
        if (sync.IsOnline)
        {
            // Синхронизация заметок с сервером
            var server = await api.GetNotesAsync();
            foreach (var n in server)
                await db.SaveNoteAsync(new LocalNote { ServerId = n.NoteId, Title = n.Title, Body = n.Body, UpdatedAt = n.UpdatedAt, IsSynced = true });
        }
        Notes.Clear();
        foreach (var n in await db.GetNotesAsync()) Notes.Add(n);
    });

    [RelayCommand] private static async Task NewAsync() => await Shell.Current.GoToAsync("noteedit");

    [RelayCommand] private static async Task OpenAsync(LocalNote note) => await Shell.Current.GoToAsync($"noteedit?id={note.Id}");
}

[QueryProperty(nameof(NoteId), "id")]
public partial class NoteEditViewModel(ApiService api, LocalDb db, SyncService sync) : BaseViewModel
{
    [ObservableProperty] private int _noteId;
    [ObservableProperty] private string _noteTitle = "";
    [ObservableProperty] private string _body = "";
    [ObservableProperty] private string _attachmentsText = "";

    public ObservableCollection<string> Attachments { get; } = [];

    partial void OnNoteIdChanged(int value) => _ = LoadAsync();

    public async Task LoadAsync()
    {
        if (NoteId <= 0) return;
        var note = (await db.GetNotesAsync()).FirstOrDefault(n => n.Id == NoteId);
        if (note is null) return;
        NoteTitle = note.Title;
        Body = note.Body;
        Attachments.Clear();
        foreach (var a in JsonSerializer.Deserialize<List<string>>(note.AttachmentsJson) ?? []) Attachments.Add(a);
    }

    // Форматирование текста (жирный, списки)
    [RelayCommand] private void Bold() => Body += " **важный текст**";
    [RelayCommand] private void List() => Body += (Body.EndsWith('\n') || Body.Length == 0 ? "" : "\n") + "• ";

    [RelayCommand]
    private async Task AttachPhotoAsync() => await PickAsync(false);

    [RelayCommand]
    private async Task AttachVideoAsync() => await PickAsync(true);

    private async Task PickAsync(bool video)
    {
        try
        {
            var file = video ? await MediaPicker.Default.PickVideoAsync() : await MediaPicker.Default.PickPhotoAsync();
            if (file is null) return;
            Attachments.Add(file.FileName);
            Message = (video ? "Видео" : "Фото") + " прикреплено: " + file.FileName;
        }
        catch (Exception ex) { Message = "Не удалось выбрать файл: " + ex.Message; }
    }

    // Голосовой ввод
    [RelayCommand]
    private async Task VoiceAsync()
    {
        try
        {
            await CommunityToolkit.Maui.Media.SpeechToText.Default.RequestPermissions();
            var result = await CommunityToolkit.Maui.Media.SpeechToText.Default.ListenAsync(CultureInfo.CurrentCulture, null, CancellationToken.None);
            if (result.IsSuccessful && !string.IsNullOrWhiteSpace(result.Text))
                Body += (Body.Length > 0 ? " " : "") + result.Text;
        }
        catch (Exception ex) { Message = "Голосовой ввод недоступен: " + ex.Message; }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(NoteTitle)) { Message = "Введите заголовок заметки"; return; }
        var note = new LocalNote
        {
            Id = NoteId > 0 ? NoteId : 0,
            Title = NoteTitle.Trim(),
            Body = Body,
            AttachmentsJson = JsonSerializer.Serialize(Attachments.ToList()),
            UpdatedAt = DateTime.Now,
            IsSynced = false
        };
        await db.SaveNoteAsync(note);
        if (sync.IsOnline)
        {
            try
            {
                await api.CreateNoteAsync(new NoteCreateDto(note.Title, note.Body,
                    Attachments.Select(a => new NoteAttachmentDto(0, a.EndsWith(".mp4") ? "video" : "photo", a, "")).ToList()));
                note.IsSynced = true;
                await db.SaveNoteAsync(note);
            }
            catch { await sync.EnqueueAsync("note", 0, new NoteCreateDto(note.Title, note.Body, [])); }
        }
        else
        {
            await sync.EnqueueAsync("note", 0, new NoteCreateDto(note.Title, note.Body, []));
        }
        await Shell.Current.GoToAsync("..");
    }
}
