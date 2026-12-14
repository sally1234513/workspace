using System.Text;
using ClosedXML.Excel;
using SkiaSharp;

// =====================================================================================
//  Вспомогательный инструмент: аватары пользователей и примеры файлов импорта
//  Запуск: dotnet run --project tools/Vending.Tools -- avatars | import-samples
// =====================================================================================

var root = FindRoot();
var cmd = args.Length > 0 ? args[0] : "all";

if (cmd is "avatars" or "all") Avatars();
if (cmd is "import-samples" or "all") ImportSamples();

string FindRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "VendingSystem.sln"))) dir = dir.Parent;
    return dir?.FullName ?? Directory.GetCurrentDirectory();
}

void Avatars()
{
    var folder = Path.Combine(root, "src", "Vending.Api", "wwwroot", "avatars");
    Directory.CreateDirectory(folder);
    var users = new (string Initials, string Color)[]
    {
        ("ПИ", "#2563EB"), ("СА", "#16A34A"), ("КА", "#F59E0B"), ("МД", "#7C3AED"),
        ("ВС", "#DC2626"), ("СА", "#0891B2"), ("КЕ", "#DB2777"), ("ЛА", "#4B5563")
    };
    for (var i = 0; i < users.Length; i++)
    {
        using var surface = SKSurface.Create(new SKImageInfo(256, 256));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.DrawCircle(128, 128, 128, new SKPaint { Color = SKColor.Parse(users[i].Color), IsAntialias = true });
        var typeface = SKTypeface.FromFamilyName("DejaVu Sans", SKFontStyle.Bold)
                       ?? SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold)
                       ?? SKTypeface.Default;
        var textPaint = new SKPaint
        {
            Color = SKColors.White,
            IsAntialias = true,
            Typeface = typeface,
            TextSize = 96,
            TextAlign = SKTextAlign.Center
        };
        canvas.DrawText(users[i].Initials, 128, 128 + 34, textPaint);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(folder, $"user{i + 1}.png"), data.ToArray());
    }
    Console.WriteLine($"Аватары сохранены: {folder}");
}

void ImportSamples()
{
    var folder = Path.Combine(root, "import");
    Directory.CreateDirectory(folder);
    var headers = new[]
    {
        "Название", "Компания", "Модель", "Серийный номер", "Инвентарный номер", "Адрес", "Место",
        "Дата изготовления", "Дата ввода в эксплуатацию", "Статус", "Тип подключения", "Время обслуживания",
        "Ресурс", "Дата последней поверки", "Межповерочный интервал", "Дата следующего обслуживания"
    };
    var valid = new[]
    {
        new[] { "ТА-101 ТЦ «Щёлковский»", "ООО «Торговый Дом Венд»", "Foodbox 2", "IMP-2026-101", "ТА-10101", "г. Москва, ул. Щёлковская, д. 5", "ТЦ, 1 этаж", "15.03.2026", "01.04.2026", "Работает", "Ethernet", "2", "20000", "01.06.2026", "6", "20.01.2027" },
        new[] { "ТА-102 БЦ «Навигатор»", "ООО «Кофе-Мастер»", "BevMax 4", "IMP-2026-102", "ТА-10102", "г. Москва, ул. Офисная, д. 1", "Холл", "10.02.2026", "25.02.2026", "Работает", "GSM-модем", "3", "15000", "15.07.2026", "12", "15.03.2027" },
        new[] { "ТА-103 Склад «Север»", "ООО «Снек-Логистик»", "Vision", "IMP-2026-103", "ТА-10103", "г. Ярославль, ул. Складская, д. 1", "Склад", "05.01.2026", "20.01.2026", "Работает", "Wi-Fi", "2", "18000", "", "", "20.02.2027" },
        new[] { "ТА-104 Фитнес «Атлетика»", "ИП Смирнов А.В.", "Aria 60", "IMP-2026-104", "ТА-10104", "г. Химки, ул. Спортивная, д. 8", "Ресепшн", "01.06.2026", "15.06.2026", "Работает", "Ethernet", "1", "14000", "01.07.2026", "6", "01.08.2027" }
    };
    var invalid = new[]
    {
        new[] { "ТА-201 Офис", "ООО «Кофе-Мастер»", "BevMax 4", "UVF-2023-00011", "ТА-10201", "г. Москва, ул. Офисная, д. 1", "Холл", "15.03.2026", "01.04.2026", "Работает", "Ethernet", "2", "15000", "", "", "" },
        new[] { "ТА-202 Склад", "ООО «Ромашка»", "Foodbox 2", "IMP-2026-202", "ТА-10202", "г. Москва, ул. Складская, д. 1", "Склад", "15.03.2026", "32.04.2026", "Работает", "Ethernet", "25", "15000", "", "", "" },
        new[] { "ТА-203 Вокзал", "ООО «Торговый Дом Венд»", "Concerto", "IMP-2026-203", "ТА-10203", "г. Москва, ул. Вокзальная, д. 1", "Зал ожидания", "15.03.2026", "01.04.2026", "Работает", "Ethernet", "2", "-500", "01.01.2027", "6", "" }
    };

    // CSV (разделитель ';', UTF-8 с BOM - для корректного открытия в Excel)
    var sb = new StringBuilder();
    sb.AppendLine(string.Join(';', headers));
    foreach (var r in valid) sb.AppendLine(string.Join(';', r));
    File.WriteAllText(Path.Combine(folder, "ТА_импорт_пример.csv"), sb.ToString(), new UTF8Encoding(true));

    var sb2 = new StringBuilder();
    sb2.AppendLine(string.Join(';', headers));
    foreach (var r in invalid) sb2.AppendLine(string.Join(';', r));
    File.WriteAllText(Path.Combine(folder, "ТА_импорт_с_ошибками.csv"), sb2.ToString(), new UTF8Encoding(true));

    // XLSX
    using (var wb = new XLWorkbook())
    {
        var ws = wb.AddWorksheet("Торговые автоматы");
        for (var c = 0; c < headers.Length; c++) ws.Cell(1, c + 1).Value = headers[c];
        ws.Row(1).Style.Font.Bold = true;
        ws.Row(1).Style.Fill.BackgroundColor = XLColor.FromHtml("#DBEAFE");
        for (var r = 0; r < valid.Length; r++)
            for (var c = 0; c < headers.Length; c++)
                ws.Cell(r + 2, c + 1).Value = valid[r][c];
        ws.Columns().AdjustToContents();
        wb.SaveAs(Path.Combine(folder, "ТА_импорт_пример.xlsx"));
    }
    Console.WriteLine($"Примеры файлов импорта сохранены: {folder}");
}
