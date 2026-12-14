using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vending.Desktop;
using Vending.Desktop.Services;
using Vending.Desktop.ViewModels;
using Vending.Desktop.Views;
using Vending.Shared;

// =====================================================================================
//  Сценарий снятия скриншотов настольного приложения (реальные окна, реальный API).
//  Запуск: dotnet run --project tools/Vending.Screenshots -- <папка> [шаг]
//  Шаги: desktop (по умолчанию) | desktop-rest
// =====================================================================================

var ru = new System.Globalization.CultureInfo("ru-RU");
System.Globalization.CultureInfo.DefaultThreadCurrentCulture = ru;
System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = ru;
Thread.CurrentThread.CurrentCulture = ru;

var outDir = Path.GetFullPath(args.Length > 0 ? args[0] : "screenshots/desktop");
var step = args.Length > 1 ? args[1] : "desktop";
Directory.CreateDirectory(outDir);

AppServices.Api.BaseUrl = Environment.GetEnvironmentVariable("VENDING_API_URL") ?? "http://127.0.0.1:5080";

// Сценарий всегда начинается с экрана входа - сохранённая сессия не используется
try { File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VendingDesktop", "session.json")); } catch { }

AppBuilder.Configure<App>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .WithInterFont()
    .SetupWithoutStarting();

var task = step == "desktop-rest" ? RestAsync() : DesktopAsync();
while (!task.IsCompleted)
{
    Dispatcher.UIThread.RunJobs();
    Thread.Sleep(15);
}
if (task.IsFaulted)
{
    Console.WriteLine(task.Exception);
    return 1;
}
Console.WriteLine("Готово: " + outDir);
return 0;

// ------------------------------- Вспомогательные функции ---------------------------
async Task CaptureAsync(Window window, string name)
{
    window.UpdateLayout();
    for (var i = 0; i < 8; i++)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        await Task.Delay(70);
    }
    var frame = window.CaptureRenderedFrame();
    if (frame is null) { Console.WriteLine($"[WARN] нет кадра для {name}"); return; }
    await using var fs = File.Create(Path.Combine(outDir, name + ".png"));
    frame.Save(fs);
    Console.WriteLine($"  + {name}.png");
}

async Task WaitAsync(int ms)
{
    var end = DateTime.UtcNow.AddMilliseconds(ms);
    while (DateTime.UtcNow < end) { Dispatcher.UIThread.RunJobs(); await Task.Delay(40); }
}

async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 15000)
{
    var end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
    while (!condition() && DateTime.UtcNow < end) { Dispatcher.UIThread.RunJobs(); await Task.Delay(60); }
    await WaitAsync(300);
}

async Task WaitToastsAsync() => await WaitAsync(800);

async Task<Window> ShowToastAsync(string level, string title, string message, int? machineId = null)
{
    AppServices.Notifications.Push(level, title, message, machineId);
    await WaitUntilAsync(() => AppServices.Notifications.Active.Count > 0, 5000);
    await WaitAsync(500);
    return (Window)AppServices.MainWindow!;
}

void CloseToasts() => AppServices.Notifications.Clear();

MenuItemViewModel? Find(MenuItemViewModel m, string key) =>
    m.Key == key ? m : m.Children.Select(c => Find(c, key)).FirstOrDefault(x => x != null);

void Navigate(MainViewModel vm, string key) =>
    vm.Menu.Select(m => Find(m, key)).First(x => x != null)!.NavigateCommand.Execute(null);

Button? DialogButton(Window dialog, string text) =>
    dialog.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Content as string == text);

async Task<(MainViewModel Vm, Window Win)> LoginAsync()
{
    var loginVm = AppServices.CreateLogin();
    loginVm.Password = "Password123!";
    var login = new LoginWindow { DataContext = loginVm, Width = 480, Height = 600 };
    login.Show();
    await CaptureAsync(login, "01_Вход");

    loginVm.Password = "неверный";
    await loginVm.LoginCommand.ExecuteAsync(null);
    await CaptureAsync(login, "02_Вход_ошибка");

    loginVm.Password = "Password123!";
    await loginVm.LoginCommand.ExecuteAsync(null);
    await WaitUntilAsync(() => AppServices.Api.CurrentUser is not null);

    var mainVm = AppServices.CreateMain(new LoginResponse("", "", 0, AppServices.Api.CurrentUser!));
    var main = new MainWindow { DataContext = mainVm, Width = 1560, Height = 950 };
    AppServices.MainWindow = main;
    main.Show();
    login.Close();
    await WaitUntilAsync(() => mainVm.CurrentPage is HomeViewModel { Data: not null } && mainVm.UserPhoto is not null);
    return (mainVm, main);
}

// ------------------------------- Сценарий ------------------------------------------
async Task DesktopAsync()
{
    var (vm, main) = await LoginAsync();
    await CaptureAsync(main, "03_Главная");

    // Push-уведомления
    await ShowToastAsync("critical", "Ошибка: Нет сдачи", "Используйте точную сумму.", 4);
    await CaptureAsync(main, "04_Уведомление_критическое");
    CloseToasts(); await WaitToastsAsync();
    await ShowToastAsync("warning", "Внимание: Заканчивается товар A1", "Осталось 2 шт.", 9);
    await CaptureAsync(main, "05_Уведомление_предупреждение");
    CloseToasts(); await WaitToastsAsync();
    await ShowToastAsync("info", "Успешно: Товар выдан", "Спасибо за покупку!", 11);
    await CaptureAsync(main, "06_Уведомление_информационное");
    CloseToasts(); await WaitToastsAsync();

    // Плитки: скрытие и настройка
    var home = (HomeViewModel)vm.CurrentPage!;
    var news = home.Tiles.First(t => t.Key == "news");
    home.HideTileCommand.Execute(news);
    home.ToggleSettingsCommand.Execute(null);
    await CaptureAsync(main, "07_Главная_скрытые_плитки");
    home.ShowTileCommand.Execute(news);
    home.ToggleSettingsCommand.Execute(null);

    // Перетаскивание плитки (drag-and-drop)
    try
    {
        var tiles = main.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("tile") && b.IsVisible).ToList();
        var from = tiles.First(b => b.DataContext is TileViewModel { Key: "news" });
        var to = tiles.First(b => b.DataContext is TileViewModel { Key: "efficiency" });
        var p1 = from.TranslatePoint(new Point(20, 20), main) ?? new Point(10, 10);
        var p2 = to.TranslatePoint(new Point(20, 20), main) ?? new Point(10, 10);
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText("news"));
        main.DragDrop(p2, RawDragEventType.DragEnter, data, DragDropEffects.Move, RawInputModifiers.None);
        main.DragDrop(p2, RawDragEventType.DragOver, data, DragDropEffects.Move, RawInputModifiers.None);
        main.DragDrop(p2, RawDragEventType.Drop, data, DragDropEffects.Move, RawInputModifiers.None);
        await WaitAsync(300);
        await CaptureAsync(main, "08_Главная_перетаскивание_плиток");
        home.ResetTilesCommand.Execute(null);
        Console.WriteLine("  drag-and-drop: " + string.Join(",", home.Tiles.Select(t => t.Key)));
    }
    catch (Exception ex) { Console.WriteLine("  drag-and-drop пропущен: " + ex.Message); }

    // Свернутая боковая панель
    vm.ToggleSidebarCommand.Execute(null);
    await CaptureAsync(main, "09_Боковая_панель_свернута");
    vm.ToggleSidebarCommand.Execute(null);

    // Монитор ТА
    Navigate(vm, "monitor");
    await WaitUntilAsync(() => vm.CurrentPage is MonitorViewModel { Items.Count: > 0 });
    await WaitUntilAsync(() => AppServices.Notifications.Active.Count > 0, 4000);
    await CaptureAsync(main, "10_Монитор_ТА");
    CloseToasts(); await WaitToastsAsync();

    var mon = (MonitorViewModel)vm.CurrentPage!;
    mon.SelectedState = mon.States[2];
    await mon.ApplyCommand.ExecuteAsync(null);
    await CaptureAsync(main, "11_Монитор_фильтр_не_работает");
    CloseToasts(); await WaitToastsAsync();
    mon.SelectedState = mon.States[3];
    mon.SelectedConnection = mon.ConnectionTypes.First(c => c.Name == "Нет подключения");
    await mon.ApplyCommand.ExecuteAsync(null);
    await CaptureAsync(main, "12_Монитор_нет_результатов");
    await mon.ResetCommand.ExecuteAsync(null);
    CloseToasts(); await WaitToastsAsync();

    // Детальные отчёты
    Navigate(vm, "reports-sales");
    await WaitUntilAsync(() => vm.CurrentPage is ReportsViewModel { Data: not null });
    await CaptureAsync(main, "13_Отчеты_продажи");
    Navigate(vm, "reports-products");
    await WaitAsync(400);
    await CaptureAsync(main, "14_Отчеты_товары");
    Navigate(vm, "reports-services");
    await WaitAsync(400);
    await CaptureAsync(main, "15_Отчеты_обслуживание");

    // Учёт ТМЦ
    Navigate(vm, "tmc-stock");
    await WaitUntilAsync(() => vm.CurrentPage is TmcViewModel { Items.Count: > 0 });
    await CaptureAsync(main, "16_ТМЦ_остатки");
    Navigate(vm, "tmc-movements");
    await WaitAsync(400);
    await CaptureAsync(main, "17_ТМЦ_движения");

    // Администрирование: торговые автоматы
    Navigate(vm, "admin-machines");
    await WaitUntilAsync(() => vm.CurrentPage is MachinesViewModel { Items.Count: > 0 });
    await CaptureAsync(main, "18_Админ_ТА_таблица");

    var machines = (MachinesViewModel)vm.CurrentPage!;

    // Пагинация: по 5 строк на странице
    machines.PageSize = 5;
    await WaitUntilAsync(() => machines.Items.Count == 5 && machines.Total == 12);
    await CaptureAsync(main, "18а_Админ_ТА_пагинация");
    machines.PageSize = 10;
    await WaitUntilAsync(() => machines.Items.Count == 10);

    // Фильтр по названию автомата
    machines.Search = "Химки";
    await machines.SearchCommand.ExecuteAsync(null);
    await WaitUntilAsync(() => machines.Items.Count == 1 && machines.Total == 1);
    await CaptureAsync(main, "18б_Админ_ТА_фильтр");
    machines.Search = "";
    await machines.SearchCommand.ExecuteAsync(null);
    await WaitUntilAsync(() => machines.Items.Count == 10 && machines.Total == 12);

    // Экспорт данных (CSV, PDF, HTML) - файлы сохраняются в docs/export_samples
    var exportDir = Path.GetFullPath(Path.Combine(outDir, "..", "..", "docs", "export_samples"));
    Directory.CreateDirectory(exportDir);
    foreach (var fmt in new[] { "csv", "pdf", "html" })
    {
        var (data, fileName) = await AppServices.Api.DownloadAsync($"/api/machines/export?format={fmt}");
        await File.WriteAllBytesAsync(Path.Combine(exportDir, fileName), data);
        Console.WriteLine($"  + экспорт {fileName} ({data.Length} байт)");
    }

    machines.SetTileViewCommand.Execute(null);
    await CaptureAsync(main, "19_Админ_ТА_плитка");
    machines.SetTableViewCommand.Execute(null);

    machines.SelectedFolder = machines.Folders.First(f => f.CompanyId == 2);
    await WaitAsync(600);
    await CaptureAsync(main, "20_Админ_ТА_папка_франчайзи");
    machines.SelectedFolder = machines.Folders[0];
    await WaitAsync(600);

    // Диалог подтверждения удаления
    var target = machines.Items.First(m => m.MachineId == 10);
    var delTask = machines.DeleteCommand.ExecuteAsync(target);
    await WaitUntilAsync(() => main.OwnedWindows.Count > 0, 5000);
    var delDialog = main.OwnedWindows[0];
    await CaptureAsync(delDialog, "21_Удаление_ТА_подтверждение");
    DialogButton(delDialog, "Отмена")?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    await delTask;
    await WaitAsync(300);

    // Отвязка модема
    var withModem = machines.Items.First(m => m.ModemId is not null);
    var unbindTask = machines.UnbindModemCommand.ExecuteAsync(withModem);
    await WaitUntilAsync(() => main.OwnedWindows.Count > 0, 5000);
    var unbindDialog = main.OwnedWindows[0];
    await CaptureAsync(unbindDialog, "22_Отвязка_модема_подтверждение");
    DialogButton(unbindDialog, "Да")?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    await unbindTask;
    await WaitUntilAsync(() => machines.Items.Any(m => m.MachineId == withModem.MachineId && m.ModemId is null));
    await CaptureAsync(main, "23_ТА_после_отвязки_модема");
    CloseToasts(); await WaitToastsAsync();

    // Добавление ТА (форма)
    var dict = await AppServices.Api.GetDictionariesAsync();
    var editVm = new MachineEditViewModel(AppServices.Api, dict, null);
    await editVm.InitAsync();
    var editWin = new MachineEditWindow { DataContext = editVm };
    editWin.Show(main);
    await CaptureAsync(editWin, "24_Добавление_ТА");
    editVm.Name = "ТА-013 БЦ «Тест»";
    editVm.Address = "г. Москва, ул. Тестовая, д. 1";
    editVm.SerialNumber = "UVF-2023-00011";
    editVm.InventoryNumber = "ТА-90013";
    await editVm.SaveCommand.ExecuteAsync(editWin);
    await CaptureAsync(editWin, "25_Добавление_ТА_ошибка_дубликат");
    editVm.SerialNumber = "TST-2026-900";
    editVm.CommissionedDate = editVm.ManufactureDate!.Value.AddDays(-10);
    await editVm.SaveCommand.ExecuteAsync(editWin);
    await CaptureAsync(editWin, "26_Добавление_ТА_ошибка_дата");
    editWin.Close();

    // Редактирование существующего ТА
    var editVm2 = new MachineEditViewModel(AppServices.Api, dict, target);
    await editVm2.InitAsync();
    var editWin2 = new MachineEditWindow { DataContext = editVm2 };
    editWin2.Show(main);
    await CaptureAsync(editWin2, "27_Редактирование_ТА");
    editWin2.Close();

    // Компании, пользователи, модемы, дополнительные
    Navigate(vm, "admin-companies");
    await WaitUntilAsync(() => vm.CurrentPage is CompaniesViewModel { Items.Count: > 0 });
    await CaptureAsync(main, "28_Компании");
    Navigate(vm, "admin-users");
    await WaitUntilAsync(() => vm.CurrentPage is UsersViewModel { Items.Count: > 0 });
    var users = (UsersViewModel)vm.CurrentPage!;
    users.EditCommand.Execute(users.Items.First(u => u.RoleCode == "engineer"));
    await CaptureAsync(main, "29_Пользователи");
    Navigate(vm, "admin-modems");
    await WaitUntilAsync(() => vm.CurrentPage is ModemsViewModel { Items.Count: > 0 });
    await CaptureAsync(main, "30_Модемы");
    Navigate(vm, "admin-extra");
    await WaitUntilAsync(() => vm.CurrentPage is ExtraViewModel { Models.Count: > 0 });
    await CaptureAsync(main, "31_Дополнительные");

    // Профиль сотрудника
    var profile = new ProfileViewModel(AppServices.Api, vm.User);
    await profile.InitAsync();
    var profileWin = new ProfileWindow { DataContext = profile };
    profileWin.Show(main);
    await WaitUntilAsync(() => profile.Photo is not null);
    await CaptureAsync(profileWin, "32_Профиль_сотрудника");
    profileWin.Close();

    main.Close();
}

// Продолжение сценария после перезагрузки БД (остальные шаги)
async Task RestAsync()
{
    var (vm, main) = await LoginAsync();
    await WaitToastsAsync();
    main.Close();
}
