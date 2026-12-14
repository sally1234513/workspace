using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Vending.Diagrams;

// =====================================================================================
//  Генерация диаграмм (.drawio) и их экспорт в PDF / PNG через браузер Chrome.
//  Запуск: dotnet run --project tools/Vending.Diagrams -- [путь к Chrome]
// =====================================================================================

var root = FindRoot();
var outDir = Path.Combine(root, "docs", "diagrams");
Directory.CreateDirectory(outDir);

var files = new List<(string File, double W, double H)>
{
    (UseCases(Path.Combine(outDir, "01_Диаграмма_вариантов_использования.drawio")), 1700, 1120),
    (Idef0Context(Path.Combine(outDir, "02_IDEF0_контекстная_диаграмма.drawio")), 1500, 950),
    (Idef0Decomposition(Path.Combine(outDir, "03_IDEF0_декомпозиция_первого_уровня.drawio")), 1750, 1000),
    (Activity(Path.Combine(outDir, "04_Диаграмма_деятельности_Монитор_ТА.drawio")), 1500, 1440),
    (Wireframes(Path.Combine(outDir, "05_Wireframe_мобильного_приложения.drawio")), 1560, 1560),
    (ErDiagram(Path.Combine(outDir, "06_ER_диаграмма_БД.drawio"), Path.Combine(root, "database", "01_vending_schema_and_data.sql")), 2300, 1500)
};
Console.WriteLine("Созданы файлы .drawio:");
files.ForEach(f => Console.WriteLine("  " + Path.GetFileName(f.File)));

// Экспорт в PDF и PNG (если найден Chrome)
var chrome = args.Length > 0 ? args[0] : Environment.GetEnvironmentVariable("CHROME_PATH");
if (string.IsNullOrWhiteSpace(chrome) || !File.Exists(chrome))
{
    Console.WriteLine("Chrome не найден - экспорт в PDF/PNG пропущен (файлы .drawio можно открыть в diagrams.net).");
    return;
}

var viewer = Path.Combine(AppContext.BaseDirectory, "viewer.min.js");
if (!File.Exists(viewer)) viewer = Path.Combine(root, "tools", "Vending.Diagrams", "viewer.min.js");
var tmp = Path.Combine(Path.GetTempPath(), "vending-diagrams");
Directory.CreateDirectory(tmp);
File.Copy(viewer, Path.Combine(tmp, "viewer.min.js"), true);
var libPath = Environment.GetEnvironmentVariable("CHROME_LD_LIBRARY_PATH");

foreach (var (file, w, h) in files)
{
    var xml = File.ReadAllText(file);
    var cfg = JsonSerializer.Serialize(new { xml, toolbar = "", resize = false, nav = false, zoom = 1 });
    var html = $@"<!DOCTYPE html><html><head><meta charset=""utf-8"">
<style>@page {{ size: {w}px {h}px; margin: 0; }} html,body{{margin:0;padding:0;background:#fff;}} #g{{width:{w}px;height:{h}px;}}</style>
<script src=""viewer.min.js""></script></head><body>
<div class=""mxgraph"" id=""g"" style=""max-width:100%;border:1px solid transparent;"" data-mxgraph=""{System.Net.WebUtility.HtmlEncode(cfg)}""></div>
<script>window.addEventListener('load', function () {{ GraphViewer.createViewerForElement(document.getElementById('g')); }});</script>
</body></html>";
    var htmlFile = Path.Combine(tmp, Path.GetFileNameWithoutExtension(file) + ".html");
    File.WriteAllText(htmlFile, html);
    var baseName = Path.Combine(outDir, Path.GetFileNameWithoutExtension(file));
    Run(chrome, $"--headless=new --no-sandbox --disable-gpu --hide-scrollbars --virtual-time-budget=10000 --window-size={w},{h} --screenshot=\"{baseName}.png\" \"file://{htmlFile}\"");
    Run(chrome, $"--headless=new --no-sandbox --disable-gpu --no-pdf-header-footer --virtual-time-budget=10000 --print-to-pdf=\"{baseName}.pdf\" \"file://{htmlFile}\"");
    Console.WriteLine($"  + {Path.GetFileName(baseName)}.pdf / .png");
}

void Run(string exe, string arguments)
{
    var psi = new ProcessStartInfo(exe, arguments) { RedirectStandardError = true, RedirectStandardOutput = true };
    if (!string.IsNullOrEmpty(libPath)) psi.Environment["LD_LIBRARY_PATH"] = libPath;
    using var p = Process.Start(psi)!;
    p.WaitForExit(60000);
}

string FindRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "VendingSystem.sln"))) dir = dir.Parent;
    return dir?.FullName ?? Directory.GetCurrentDirectory();
}

// =====================================================================================
//  1. Диаграмма вариантов использования
// =====================================================================================
static string UseCases(string file)
{
    var b = new DrawioBuilder { PageWidth = 1700, PageHeight = 1120 };
    b.Shape("sys", "Информационная система сети вендинговых аппаратов", 280, 30, 1240, 1060, DrawioBuilder.Boundary);
    b.Shape("a1", "Франчайзер\n(администратор / оператор)", 60, 330, 60, 100, DrawioBuilder.Actor);
    b.Shape("a2", "Выездной инженер", 60, 820, 60, 100, DrawioBuilder.Actor);
    b.Shape("a3", "API-эмулятор\nтелеметрии ТА", 1580, 200, 90, 70, DrawioBuilder.External);
    b.Shape("a4", "Датчики ТА\n(мониторинг)", 1580, 640, 90, 70, DrawioBuilder.External);

    double[] cx = [320, 620, 920, 1220];
    double[] ry = [110, 190, 270, 350, 430, 510, 590, 670, 750, 830, 910, 990];
    void Uc(string key, string text, int col, int row) => b.Shape(key, text, cx[col], ry[row], 250, 62, DrawioBuilder.UseCase);

    b.Label("Авторизация", cx[0], 70, 250, 30, DrawioBuilder.Caption);
    Uc("login", "Войти в систему (JWT)", 0, 0);
    Uc("refresh", "Обновить токен", 0, 1);
    Uc("logout", "Выйти из системы", 0, 2);

    b.Label("Главная (desktop)", cx[1], 70, 250, 30, DrawioBuilder.Caption);
    Uc("eff", "Просмотреть эффективность\nи состояние сети", 1, 0);
    Uc("dyn", "Анализировать динамику продаж", 1, 1);
    Uc("news", "Читать новости", 1, 2);
    Uc("tiles", "Настроить плитки\n(перетаскивание, скрытие)", 1, 3);

    b.Label("Монитор ТА", cx[2], 70, 250, 30, DrawioBuilder.Caption);
    Uc("filter", "Фильтровать ТА", 2, 0);
    Uc("tele", "Просмотреть телеметрию ТА", 2, 1);
    Uc("push", "Получить push-уведомление", 2, 2);

    b.Label("Администрирование", cx[3], 70, 250, 30, DrawioBuilder.Caption);
    Uc("manage", "Управлять ТА\n(добавить, изменить, удалить)", 3, 0);
    Uc("unbind", "Отвязать модем от ТА", 3, 1);
    Uc("comp", "Управлять компаниями\nи пользователями", 3, 2);
    Uc("modem", "Управлять модемами", 3, 3);
    Uc("export", "Экспортировать данные\n(CSV, PDF, HTML)", 3, 4);
    Uc("tmc", "Учитывать ТМЦ", 3, 5);

    b.Label("Web-модуль", cx[1], 470, 250, 30, DrawioBuilder.Caption);
    Uc("import", "Импортировать ТА из файла", 1, 5);
    Uc("cal", "Просмотреть календарь ТО", 1, 6);
    Uc("gen", "Сформировать заявки", 1, 7);
    Uc("assign", "Распределять заявки\n(drag-and-drop)", 1, 8);
    Uc("commit", "Подтвердить расписание\n(«Сформировать»)", 1, 9);

    b.Label("Мобильный модуль", cx[2], 470, 250, 30, DrawioBuilder.Caption);
    Uc("accept", "Принять / отклонить наряд", 2, 5);
    Uc("proto", "Заполнить протокол осмотра", 2, 6);
    Uc("note", "Создать заметку", 2, 7);
    Uc("photo", "Фото- и видеофиксация", 2, 8);

    Uc("sql", "Проверить ограничения\nсредствами SQL", 3, 7);
    Uc("load", "Учесть нагрузку и навыки\nинженеров", 3, 8);
    Uc("apidata", "Получить данные\nиз API-эмулятора", 2, 10);
    Uc("pdf", "Сохранить PDF протокола", 3, 10);

    foreach (var key in new[] { "login", "eff", "filter", "manage", "import", "assign" })
        b.Edge("a1", key, null, DrawioBuilder.Assoc, 1, 0.5, 0, 0.5);
    foreach (var key in new[] { "login", "accept", "proto", "note", "photo" })
        b.Edge("a2", key, null, DrawioBuilder.Assoc, 1, 0.5, 0, 0.5);
    b.Edge("a4", "a3", "показания", DrawioBuilder.Arrow, 0.5, 0, 0.5, 1);
    b.Edge("a3", "apidata", null, DrawioBuilder.Arrow, 0, 0.5, 1, 0.5);

    b.Edge("manage", "sql", "«include»", DrawioBuilder.Dashed, 0.5, 1, 1, 0.5);
    b.Edge("assign", "load", "«include»", DrawioBuilder.Dashed, 1, 0.5, 0, 0.5);
    b.Edge("tele", "apidata", "«include»", DrawioBuilder.Dashed, 0.5, 1, 0.5, 0);
    b.Edge("proto", "pdf", "«include»", DrawioBuilder.Dashed, 1, 0.5, 0, 0.5);
    b.Edge("push", "tele", "«extend»", DrawioBuilder.Dashed, 0, 0.5, 1, 0.5);
    return b.Save("Варианты использования", file);
}

// =====================================================================================
//  2. IDEF0: контекстная диаграмма A-0
// =====================================================================================
static string Idef0Context(string file)
{
    var b = new DrawioBuilder { PageWidth = 1500, PageHeight = 950 };
    b.Label("A-0", 40, 30, 100, 30, DrawioBuilder.Caption);
    b.Label("Контекстная диаграмма модуля «Главная» личного кабинета франчайзера", 140, 30, 900, 30, DrawioBuilder.Caption);
    b.Shape("A0", "Модуль «Главная»\nличного кабинета\nфранчайзера", 520, 380, 420, 200,
        "rounded=0;whiteSpace=wrap;html=1;fillColor=#EFF6FF;strokeColor=#1F2937;fontSize=16;fontStyle=1;");
    b.Label("A0", 880, 540, 50, 30, "text;html=1;align=right;verticalAlign=bottom;strokeColor=none;fillColor=none;fontSize=14;fontStyle=1;");

    // Входы (слева)
    b.Line(120, 440, 520, 440, "Данные о ТА, продажах,\nинкассации и обслуживании (БД)");
    b.Line(120, 540, 520, 540, "Данные телеметрии ТА\n(API-эмулятор)");
    // Выходы (справа)
    b.Line(940, 410, 1380, 410, "Процент работающих ТА\n(эффективность сети)");
    b.Line(940, 455, 1380, 455, "Состояние сети\n(диаграмма статусов)");
    b.Line(940, 500, 1380, 500, "Сводка: продажи,\nинкассация, обслуживание");
    b.Line(940, 545, 1380, 545, "Динамика продаж\nза 10 дней");
    b.Line(940, 590, 1380, 590, "Новости");
    // Управление (сверху)
    b.Line(600, 150, 600, 380, "Роль и права\nпользователя");
    b.Line(730, 150, 730, 380, "Настройки плиток\n(порядок, видимость)");
    b.Line(860, 150, 860, 380, "Фильтр: сумма /\nколичество");
    // Механизмы (снизу)
    b.Line(600, 800, 600, 580, "API-сервер\n(REST, JWT)");
    b.Line(730, 800, 730, 580, "БД PostgreSQL");
    b.Line(860, 800, 860, 580, "Сотрудник\n(франчайзер)");
    return b.Save("IDEF0 A-0", file);
}

// =====================================================================================
//  3. IDEF0: декомпозиция первого уровня A0
// =====================================================================================
static string Idef0Decomposition(string file)
{
    var b = new DrawioBuilder { PageWidth = 1750, PageHeight = 1000 };
    b.Label("A0", 40, 30, 100, 30, DrawioBuilder.Caption);
    b.Label("Декомпозиция первого уровня: модуль «Главная»", 140, 30, 800, 30, DrawioBuilder.Caption);

    const string style = "rounded=0;whiteSpace=wrap;html=1;fillColor=#EFF6FF;strokeColor=#1F2937;fontSize=13;fontStyle=1;";
    var boxes = new (string Key, string Text, double X)[]
    {
        ("A1", "Собрать данные\nо сети", 110),
        ("A2", "Рассчитать эффективность\nи состояние сети", 450),
        ("A3", "Сформировать сводку\n(продажи, инкассация,\nобслуживание)", 790),
        ("A4", "Построить динамику\nпродаж за 10 дней", 1130),
        ("A5", "Отобразить плитки\nи новости", 1470)
    };
    foreach (var (key, text, x) in boxes)
    {
        b.Shape(key, text, x, 430, 230, 150, style);
        b.Label(key, x + 180, 545, 45, 28, "text;html=1;align=right;verticalAlign=bottom;strokeColor=none;fillColor=none;fontSize=13;fontStyle=1;");
    }

    // Входы
    b.Line(30, 470, 110, 470, "");
    b.Label("Данные о ТА, продажах,\nобслуживании (БД)", 20, 400, 190, 50);
    b.Line(30, 540, 110, 540, "");
    b.Label("Данные телеметрии (API)", 20, 560, 190, 30);
    // Внутренние связи
    b.Edge("A1", "A2", "данные ТА\nи телеметрии", DrawioBuilder.Straight, 1, 0.5, 0, 0.5);
    b.Edge("A2", "A3", "эффективность,\nстатусы", DrawioBuilder.Straight, 1, 0.5, 0, 0.5);
    b.Edge("A3", "A4", "продажи\nпо дням", DrawioBuilder.Straight, 1, 0.5, 0, 0.5);
    b.Edge("A4", "A5", "динамика,\nсводка", DrawioBuilder.Straight, 1, 0.5, 0, 0.5);
    // Выходы
    b.Line(1700, 450, 1740, 450, "");
    b.Line(1700, 490, 1740, 490, "");
    b.Line(1700, 530, 1740, 530, "");
    b.Line(1700, 570, 1740, 570, "");
    b.Label("Показатели\nэффективности", 1560, 330, 170, 45);
    b.Label("Состояние сети,\nсводка, динамика,\nновости", 1560, 610, 170, 60);
    // Управление
    b.Line(225, 250, 225, 430, "Роль и права");
    b.Line(565, 250, 565, 430, "Период отчёта");
    b.Line(905, 250, 905, 430, "Данные об инкассации\nи обслуживании");
    b.Line(1245, 250, 1245, 430, "Фильтр: сумма /\nколичество");
    b.Line(1585, 250, 1585, 430, "Настройки плиток");
    // Механизмы
    b.Line(225, 760, 225, 580, "API-сервер, БД PostgreSQL");
    b.Line(905, 760, 905, 580, "Сервисы аналитики");
    b.Line(1585, 760, 1585, 580, "Сотрудник (франчайзер)");
    return b.Save("IDEF0 A0", file);
}

// =====================================================================================
//  4. Диаграмма деятельности «Монитор ТА»
// =====================================================================================
static string Activity(string file)
{
    var b = new DrawioBuilder { PageWidth = 1500, PageHeight = 1440 };
    b.Label("Диаграмма деятельности: модуль «Монитор ТА» (desktop)", 350, 15, 800, 30, DrawioBuilder.Caption);
    const string circle = "ellipse;whiteSpace=wrap;html=1;aspect=fixed;fillColor=#111827;strokeColor=#111827;";
    const string endCircle = "ellipse;whiteSpace=wrap;html=1;aspect=fixed;fillColor=#FFFFFF;strokeColor=#111827;strokeWidth=3;";
    const string bar = "rounded=0;whiteSpace=wrap;html=1;fillColor=#111827;strokeColor=#111827;";

    b.Shape("start", "", 725, 60, 34, 34, circle);
    b.Shape("p1", "Открыть модуль\n«Монитор ТА»", 620, 120, 240, 56, DrawioBuilder.Process);
    b.Shape("p2", "Загрузить список ТА из БД", 620, 210, 240, 50, DrawioBuilder.Process);
    b.Shape("fork", "", 590, 300, 300, 10, bar);
    b.Shape("p3", "Получить телеметрию\nиз API-эмулятора", 380, 350, 260, 60, DrawioBuilder.Process);
    b.Shape("p4", "Загрузить события\nи оборудование из БД", 850, 350, 260, 60, DrawioBuilder.Process);
    b.Shape("join", "", 590, 450, 300, 10, bar);
    b.Shape("p5", "Отобразить таблицу ТА:\nсвязь, загрузка, деньги, события,\nоборудование, статусы", 550, 500, 380, 76, DrawioBuilder.Process);
    b.Shape("d1", "Заданы\nфильтры?", 650, 620, 180, 80, DrawioBuilder.Decision);
    b.Shape("p6", "Автообновление\nкаждые 45 секунд", 1020, 635, 230, 50, DrawioBuilder.Process);
    b.Shape("p7", "Выбрать: общее состояние,\nтип подключения,\nдополнительный статус", 560, 750, 360, 70, DrawioBuilder.Process);
    b.Shape("p8", "Нажать «Применить»", 620, 860, 240, 46, DrawioBuilder.Process);
    b.Shape("p9", "Запросить API с фильтрами", 620, 946, 240, 46, DrawioBuilder.Process);
    b.Shape("d2", "Есть\nрезультаты?", 650, 1030, 180, 80, DrawioBuilder.Decision);
    b.Shape("p10", "Показать сообщение\n«Автоматы не найдены»", 1020, 1045, 250, 50, DrawioBuilder.Process);
    b.Shape("p11", "Отобразить ТА, пересчитать\n«Итого автоматов» и\n«Денег в автоматах»", 560, 1160, 360, 70, DrawioBuilder.Process);
    b.Shape("d3", "Критические\nстатусы?", 650, 1270, 180, 80, DrawioBuilder.Decision);
    b.Shape("p12", "Push-уведомление:\nочередь, приоритет, таймер", 1020, 1260, 280, 56, DrawioBuilder.Process);
    b.Shape("p13", "Записать в журнал событий,\nотправить на сервер", 1020, 1350, 280, 56, DrawioBuilder.Process);
    b.Shape("end", "", 727, 1390, 30, 30, endCircle);

    b.Edge("start", "p1", null, DrawioBuilder.Straight, 0.5, 1, 0.5, 0);
    b.Edge("p1", "p2", null, DrawioBuilder.Straight, 0.5, 1, 0.5, 0);
    b.Edge("p2", "fork", null, DrawioBuilder.Straight, 0.5, 1, 0.5, 0);
    b.Edge("fork", "p3", null, DrawioBuilder.Straight, 0.25, 1, 0.5, 0);
    b.Edge("fork", "p4", null, DrawioBuilder.Straight, 0.75, 1, 0.5, 0);
    b.Edge("p3", "join", null, DrawioBuilder.Straight, 0.5, 1, 0.25, 0);
    b.Edge("p4", "join", null, DrawioBuilder.Straight, 0.5, 1, 0.75, 0);
    b.Edge("join", "p5", null, DrawioBuilder.Straight, 0.5, 1, 0.5, 0);
    b.Edge("p5", "d1", null, DrawioBuilder.Straight, 0.5, 1, 0.5, 0);
    b.Edge("d1", "p6", "нет", DrawioBuilder.Arrow, 1, 0.5, 0, 0.5);
    b.Edge("p6", "p2", "цикл", DrawioBuilder.Arrow, 0.5, 0, 1, 0.5);
    b.Edge("d1", "p7", "да", DrawioBuilder.Straight, 0.5, 1, 0.5, 0);
    b.Edge("p7", "p8", null, DrawioBuilder.Straight, 0.5, 1, 0.5, 0);
    b.Edge("p8", "p9", null, DrawioBuilder.Straight, 0.5, 1, 0.5, 0);
    b.Edge("p9", "d2", null, DrawioBuilder.Straight, 0.5, 1, 0.5, 0);
    b.Edge("d2", "p10", "нет", DrawioBuilder.Arrow, 1, 0.5, 0, 0.5);
    b.Edge("d2", "p11", "да", DrawioBuilder.Straight, 0.5, 1, 0.5, 0);
    b.Edge("p11", "d3", null, DrawioBuilder.Straight, 0.5, 1, 0.5, 0);
    b.Edge("d3", "p12", "да", DrawioBuilder.Arrow, 1, 0.5, 0, 0.5);
    b.Edge("p12", "p13", null, DrawioBuilder.Straight, 0.5, 1, 0.5, 0);
    b.Edge("p13", "end", null, DrawioBuilder.Arrow, 0, 0.5, 1, 0.5);
    b.Edge("d3", "end", "нет", DrawioBuilder.Straight, 0.5, 1, 0.5, 0);
    b.Edge("p10", "end", null, DrawioBuilder.Arrow, 0, 0.5, 1, 0.5);
    return b.Save("Монитор ТА", file);
}

// =====================================================================================
//  5. Wireframe мобильного приложения инженера
// =====================================================================================
static string Wireframes(string file)
{
    var b = new DrawioBuilder { PageWidth = 1560, PageHeight = 1560 };
    b.Label("Wireframe мобильного приложения ServiceEngineer (выездной инженер)", 380, 15, 800, 30, DrawioBuilder.Caption);
    const string phone = "rounded=1;whiteSpace=wrap;html=1;arcSize=6;fillColor=#FFFFFF;strokeColor=#1F2937;strokeWidth=2;";
    const string bar = "rounded=0;whiteSpace=wrap;html=1;fillColor=#2563EB;strokeColor=#2563EB;fontColor=#FFFFFF;fontSize=14;fontStyle=1;";
    const string status = "rounded=0;whiteSpace=wrap;html=1;fillColor=#0F172A;strokeColor=#0F172A;fontColor=#FFFFFF;fontSize=10;";
    const string nav = "rounded=0;whiteSpace=wrap;html=1;fillColor=#F3F4F6;strokeColor=#D1D5DB;fontSize=9;fontColor=#6B7280;";
    const string input = "rounded=1;whiteSpace=wrap;html=1;arcSize=20;fillColor=#FFFFFF;strokeColor=#9CA3AF;fontSize=11;fontColor=#9CA3AF;align=left;spacingLeft=10;";
    const string button = "rounded=1;whiteSpace=wrap;html=1;arcSize=25;fillColor=#2563EB;strokeColor=#2563EB;fontColor=#FFFFFF;fontSize=13;fontStyle=1;";
    const string button2 = "rounded=1;whiteSpace=wrap;html=1;arcSize=25;fillColor=#EFF6FF;strokeColor=#2563EB;fontColor=#1D4ED8;fontSize=11;";
    const string card = "rounded=1;whiteSpace=wrap;html=1;arcSize=12;fillColor=#FFFFFF;strokeColor=#E5E7EB;fontSize=11;align=left;spacingLeft=10;verticalAlign=top;spacingTop=8;";
    const string placeholder = "rounded=1;whiteSpace=wrap;html=1;arcSize=12;fillColor=#E5E7EB;strokeColor=#D1D5DB;fontColor=#6B7280;fontSize=10;";

    var captions = new[]
    {
        "1. Вход (авторизация)", "2. Главная (Dashboard)", "3. Наряд (детали)", "4. Протокол осмотра",
        "5. Заметка (редактор)", "6. Мои отчёты (архив)", "7. Камера / фотофиксация", "8. Профиль и синхронизация"
    };
    for (var i = 0; i < 8; i++)
    {
        var col = i % 4;
        var row = i / 4;
        var x = 50 + col * 380;
        var y = 80 + row * 740;
        b.Label(captions[i], x, y - 34, 320, 28, DrawioBuilder.Caption);
        b.Shape("ph" + i, "", x, y, 320, 660, phone);
        b.Shape("st" + i, "9:41", x + 8, y + 8, 304, 22, status);
        b.Shape("bar" + i, captions[i].Split('.')[1].Trim().Split('(')[0].Trim(), x + 8, y + 30, 304, 44, bar);
        b.Shape("nav" + i, "Главная      Наряды      Заметки      Отчёты      Профиль", x + 8, y + 610, 304, 42, nav);

        switch (i)
        {
            case 0:
                b.Shape("l1", "V", x + 120, y + 110, 80, 80, "rounded=1;whiteSpace=wrap;html=1;arcSize=25;fillColor=#2563EB;strokeColor=#2563EB;fontColor=#FFFFFF;fontSize=40;fontStyle=1;");
                b.Shape("l2", "ServiceEngineer", x + 40, y + 200, 240, 30, "text;html=1;align=center;strokeColor=none;fillColor=none;fontSize=18;fontStyle=1;");
                b.Shape("l3", "Логин (email или табельный номер)", x + 30, y + 260, 260, 44, input);
                b.Shape("l4", "Пароль", x + 30, y + 320, 260, 44, input);
                b.Shape("l5", "Войти", x + 30, y + 390, 260, 48, button);
                b.Shape("l6", "Токен сессии сохраняется\nдля автоматического входа", x + 30, y + 460, 260, 44, DrawioBuilder.Text);
                break;
            case 1:
                b.Shape("d1", "Здравствуйте, Алексей!", x + 24, y + 86, 272, 30, "text;html=1;align=left;strokeColor=none;fillColor=none;fontSize=16;fontStyle=1;");
                b.Shape("d2", "📷 Сфотографировать", x + 24, y + 126, 130, 64, button2);
                b.Shape("d3", "🎥 Записать видео", x + 166, y + 126, 130, 64, button2);
                b.Shape("d4", "📝 Создать заметку", x + 24, y + 200, 130, 64, button2);
                b.Shape("d5", "🗂 Мои отчёты", x + 166, y + 200, 130, 64, button2);
                b.Shape("d6", "Назначенные наряды (по дате)", x + 24, y + 280, 272, 24, "text;html=1;align=left;strokeColor=none;fillColor=none;fontSize=13;fontStyle=1;");
                b.Shape("d7", "ЗН-00001 · ТА-001 БЦ «Омега»\nПлановое ТО · 13.12.2026\nСтатус: Новая", x + 24, y + 310, 272, 76, card);
                b.Shape("d8", "ЗН-00004 · ТА-004 Вокзал\nАвария · 13.12.2026\nСтатус: В работе", x + 24, y + 396, 272, 76, card);
                b.Shape("d9", "ЗН-00002 · ТА-006 ТК «Лента»\nПлановое ТО · 14.12.2026\nСтатус: Новая", x + 24, y + 482, 272, 76, card);
                break;
            case 2:
                b.Shape("o1", "ЗН-00001\nПлановое ТО\n\nТА-001 БЦ «Омега»\nАдрес: г. Москва, ул. Ленина, 10\nСрок: 13.12.2026\n\nМодель: Foodbox 2\nСерийный №: UVF-2023-00011\nИнвентарный №: ТА-00001\nСтатус ТА: Работает\nРесурс / наработка: 20000 / 17600 ч", x + 24, y + 86, 272, 300, card);
                b.Shape("o2", "Принять наряд", x + 24, y + 410, 272, 48, button);
                b.Shape("o3", "Отклонить (указать причину)", x + 24, y + 470, 272, 44, "rounded=1;whiteSpace=wrap;html=1;arcSize=25;fillColor=#DC2626;strokeColor=#DC2626;fontColor=#FFFFFF;fontSize=12;");
                b.Shape("o4", "После принятия открывается\nпротокол осмотра", x + 24, y + 528, 272, 44, DrawioBuilder.Text);
                break;
            case 3:
                b.Shape("p1", "Место: БЦ «Омега», холл\nМодель: Foodbox 2\nДата: 13.12.2026 10:00\nФИО: Кузнецов А.П.", x + 24, y + 86, 272, 86, card);
                b.Shape("p2", "☑ Проверка общего состояния\n☑ Оценка износа компонентов\n☑ Замеры параметров\n☑ Профилактические мероприятия", x + 24, y + 182, 272, 96, card);
                b.Shape("p3", "Показания счётчика (0–65000)", x + 24, y + 288, 272, 44, input);
                b.Shape("p4", "Фото оборудования (не менее 4)", x + 24, y + 342, 272, 28, DrawioBuilder.Text);
                b.Shape("p5", "[фото]", x + 24, y + 372, 60, 60, placeholder);
                b.Shape("p6", "[фото]", x + 92, y + 372, 60, 60, placeholder);
                b.Shape("p7", "[фото]", x + 160, y + 372, 60, 60, placeholder);
                b.Shape("p8", "+", x + 228, y + 372, 60, 60, button2);
                b.Shape("p9", "Подпись клиента", x + 24, y + 446, 272, 44, input);
                b.Shape("p10", "Сохранить протокол", x + 24, y + 510, 272, 48, button);
                break;
            case 4:
                b.Shape("n1", "Заголовок заметки", x + 24, y + 86, 272, 44, input);
                b.Shape("n2", "B   •   Фото   Видео   🎤", x + 24, y + 140, 272, 40, button2);
                b.Shape("n3", "Текст заметки:\n\nЗаменён ремень привода.\nПроверить натяжение через месяц.", x + 24, y + 190, 272, 200, card);
                b.Shape("n4", "📎 photo_01.jpg", x + 24, y + 400, 272, 30, DrawioBuilder.Text);
                b.Shape("n5", "Сохранить", x + 24, y + 440, 272, 48, button);
                break;
            case 5:
                b.Shape("r1", "ЗН-00010 · ТА-005 Невский, 28\n13.12.2026 · PDF сохранён", x + 24, y + 86, 272, 70, card);
                b.Shape("r2", "Открыть PDF", x + 24, y + 162, 272, 40, button2);
                b.Shape("r3", "ЗН-00008 · ТА-008 Фитнес-клуб\n10.12.2026 · PDF сохранён", x + 24, y + 222, 272, 70, card);
                b.Shape("r4", "Открыть PDF", x + 24, y + 298, 272, 40, button2);
                b.Shape("r5", "ЗН-00007 · ТА-007 БЦ «Символ»\n05.12.2026 · PDF сохранён", x + 24, y + 358, 272, 70, card);
                b.Shape("r6", "Открыть PDF", x + 24, y + 434, 272, 40, button2);
                break;
            case 6:
                b.Shape("c1", "Предпросмотр камеры", x + 24, y + 86, 272, 360, placeholder);
                b.Shape("c2", "●", x + 136, y + 470, 48, 48, "ellipse;whiteSpace=wrap;html=1;fillColor=#DC2626;strokeColor=#B91C1C;fontColor=#FFFFFF;fontSize=20;");
                b.Shape("c3", "Фото до ремонта", x + 24, y + 530, 130, 40, button2);
                b.Shape("c4", "Фото после ремонта", x + 166, y + 530, 130, 40, button2);
                break;
            default:
                b.Shape("u1", "И", x + 120, y + 96, 80, 80, "ellipse;whiteSpace=wrap;html=1;fillColor=#2563EB;strokeColor=#2563EB;fontColor=#FFFFFF;fontSize=34;fontStyle=1;");
                b.Shape("u2", "Кузнецов Алексей Петрович\nВыездной инженер", x + 40, y + 180, 240, 50, "text;html=1;align=center;strokeColor=none;fillColor=none;fontSize=13;fontStyle=1;");
                b.Shape("u3", "Тёмная тема", x + 24, y + 240, 272, 44, input);
                b.Shape("u4", "Действий в очереди: 0", x + 24, y + 296, 272, 30, DrawioBuilder.Text);
                b.Shape("u5", "Синхронизировать с сервером", x + 24, y + 330, 272, 44, button2);
                b.Shape("u6", "Выйти из приложения", x + 24, y + 390, 272, 44, "rounded=1;whiteSpace=wrap;html=1;arcSize=25;fillColor=#DC2626;strokeColor=#DC2626;fontColor=#FFFFFF;fontSize=12;");
                break;
        }
    }
    return b.Save("Wireframe", file);
}

// =====================================================================================
//  6. ER-диаграмма базы данных (строится автоматически по SQL-скрипту)
// =====================================================================================
static string ErDiagram(string file, string sqlFile)
{
    var tables = ParseSchema(sqlFile);
    var byName = tables.ToDictionary(t => t.Name);

    var groups = new (string Title, string Color, string[] Tables)[]
    {
        ("Справочники", "#475569", ["country", "manufacturer", "machine_type", "machine_status", "connection_type", "provider", "machine_model"]),
        ("Компании и пользователи", "#7C3AED", ["company", "user_role", "app_user", "engineer_skill", "refresh_token"]),
        ("Торговые автоматы", "#2563EB", ["modem", "vending_machine", "equipment_type", "machine_equipment", "machine_status_history"]),
        ("Товары и продажи", "#059669", ["product", "machine_inventory", "payment_method", "sale"]),
        ("Обслуживание и мониторинг", "#D97706", ["service_record", "machine_event", "machine_telemetry", "cash_collection", "notification"]),
        ("Учёт ТМЦ", "#0E7490", ["tmc_category", "tmc_item", "tmc_movement"]),
        ("Заявки и протоколы", "#DC2626", ["work_order_type", "work_order_status", "work_order", "work_order_status_history", "inspection_protocol"]),
        ("Заметки и новости", "#4B5563", ["note", "note_attachment", "news"])
    };
    var used = groups.SelectMany(g => g.Tables).ToHashSet();
    var rest = tables.Select(t => t.Name).Where(n => !used.Contains(n)).ToArray();
    if (rest.Length > 0) groups = groups.Append(("Прочие", "#4B5563", rest)).ToArray();

    const double w = 236, gapX = 58, headH = 24, rowH = 15;
    var b = new DrawioBuilder { PageWidth = 2300, PageHeight = 1500 };
    b.Label($"ER-диаграмма базы данных «ВендСеть» (3НФ) — таблиц: {tables.Count}", 30, 10, 1400, 30,
        "text;html=1;align=left;verticalAlign=middle;strokeColor=none;fillColor=none;fontSize=18;fontStyle=1;fontColor=#111827;");

    var pos = new Dictionary<string, (string Key, double X, double Y, double H)>();
    var edgeCount = new Dictionary<string, int>();
    double maxY = 0;
    for (var g = 0; g < groups.Length; g++)
    {
        var (title, color, names) = groups[g];
        var x = 30 + g * (w + gapX);
        b.Label(title, x, 46, w, 24, "text;html=1;align=center;verticalAlign=middle;strokeColor=none;fillColor=none;fontSize=12;fontStyle=1;fontColor=" + color + ";");
        double y = 78;
        foreach (var n in names)
        {
            if (!byName.TryGetValue(n, out var t)) continue;
            var h = headH + rowH * t.Cols.Count + 6;
            var rows = new StringBuilder();
            rows.Append("<table style='border-collapse:collapse;width:100%;font-family:monospace;font-size:10px'>");
            rows.Append($"<tr><td style='background:{color};color:#fff;font-weight:bold;padding:4px 6px;font-size:11px'>{n}</td></tr>");
            foreach (var c in t.Cols)
            {
                var mark = c.Pk ? "<b>PK</b>" : c.Fk is not null ? "<font color='#B45309'>FK</font>" : c.Uk ? "<font color='#047857'>UK</font>" : "&nbsp;&nbsp;&nbsp;";
                rows.Append($"<tr><td style='padding:1px 6px;white-space:nowrap'>{mark} {c.Name} <font color='#6B7280'>{c.Type}</font></td></tr>");
            }
            rows.Append("</table>");
            var key = "t_" + n;
            b.Shape(key, rows.ToString(), x, y, w, h,
                "rounded=0;whiteSpace=wrap;html=1;collapsible=0;fillColor=#FFFFFF;strokeColor=#94A3B8;align=left;verticalAlign=top;spacing=0;");
            pos[n] = (key, x, y, h);
            y += h + 22;
        }
        maxY = Math.Max(maxY, y);
    }

    const string edgeStyle = "edgeStyle=orthogonalEdgeStyle;rounded=1;html=1;endArrow=classic;strokeColor=#94A3B8;strokeWidth=1;";
    var fkCount = 0;
    foreach (var t in tables)
        foreach (var c in t.Cols.Where(c => c.Fk is not null))
        {
            if (!pos.TryGetValue(t.Name, out var child) || !pos.TryGetValue(c.Fk!, out var parent)) continue;
            var k = edgeCount.GetValueOrDefault(t.Name);
            edgeCount[t.Name] = k + 1;
            var frac = 0.15 + 0.7 * (k % 6) / 5.0;
            if (parent.X < child.X) b.Edge(child.Key, parent.Key, null, edgeStyle, 0, frac, 1, frac);
            else if (parent.X > child.X) b.Edge(child.Key, parent.Key, null, edgeStyle, 1, frac, 0, frac);
            else b.Edge(child.Key, parent.Key, null, edgeStyle, 0.5, 1, 0.5, 0);
            fkCount++;
        }

    b.Label($"Обозначения: PK — первичный ключ; FK — внешний ключ ({fkCount} связей «многие к одному»); UK — уникальное значение.",
        30, maxY + 6, 1500, 24, DrawioBuilder.Text);
    Console.WriteLine($"  ER-диаграмма: таблиц {tables.Count}, связей {fkCount}, высота {maxY + 40:0}");
    b.PageHeight = maxY + 50;
    return b.Save("ER", file);
}

static List<(string Name, List<(string Name, string Type, bool Pk, bool Uk, string? Fk)> Cols)> ParseSchema(string sqlFile)
{
    var result = new List<(string, List<(string, string, bool, bool, string?)>)>();
    string? name = null;
    var cols = new List<(string Name, string Type, bool Pk, bool Uk, string? Fk)>();
    var pk = new HashSet<string>();
    var uk = new HashSet<string>();
    foreach (var raw in File.ReadAllLines(sqlFile))
    {
        var line = raw.Trim();
        if (name is null)
        {
            var m = Regex.Match(line, @"^CREATE TABLE (\w+) \($");
            if (m.Success) { name = m.Groups[1].Value; cols = new(); pk.Clear(); uk.Clear(); }
            continue;
        }
        if (line == ");")
        {
            result.Add((name, cols.Select(c => (c.Name, c.Type, c.Pk || pk.Contains(c.Name), c.Uk || uk.Contains(c.Name), c.Fk)).ToList()));
            name = null;
            continue;
        }
        if (line.Length == 0 || line.StartsWith("--")) continue;
        if (line.StartsWith("CONSTRAINT") || line.StartsWith("PRIMARY KEY") || line.StartsWith("UNIQUE"))
        {
            var pm = Regex.Match(line, @"PRIMARY KEY \(([^)]+)\)");
            if (pm.Success) foreach (var c in pm.Groups[1].Value.Split(',')) pk.Add(c.Trim());
            var um = Regex.Match(line, @"UNIQUE \(([^)]+)\)");
            if (um.Success) foreach (var c in um.Groups[1].Value.Split(',')) uk.Add(c.Trim());
            continue;
        }
        var cm = Regex.Match(line, @"^(\w+)\s+(\w+)(?:\(([^)]*)\))?(.*)$");
        if (!cm.Success) continue;
        var type = cm.Groups[2].Value + (cm.Groups[3].Success ? "(" + cm.Groups[3].Value + ")" : "");
        var rest = cm.Groups[4].Value;
        var fk = Regex.Match(rest, @"REFERENCES\s+(\w+)");
        cols.Add((cm.Groups[1].Value, type, rest.Contains("PRIMARY KEY"), rest.Contains("UNIQUE"), fk.Success ? fk.Groups[1].Value : null));
    }
    return result;
}
