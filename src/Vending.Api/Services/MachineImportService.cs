using System.Globalization;
using System.Text;
using CsvHelper;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Vending.Api.Data;
using Vending.Shared;

namespace Vending.Api.Services;

// =====================================================================================
//  Импорт торговых автоматов из файлов .xlsx / .csv с проверкой данных
// =====================================================================================
public class MachineImportService(AppDbContext db)
{
    public static readonly string[] RequiredHeaders =
        ["Название", "Компания", "Модель", "Серийный номер", "Инвентарный номер", "Адрес", "Дата изготовления", "Дата ввода в эксплуатацию"];

    public static readonly string[] OptionalHeaders =
        ["Место", "Статус", "Тип подключения", "Время обслуживания", "Ресурс", "Дата последней поверки",
         "Межповерочный интервал", "Дата следующего обслуживания", "Дата инвентаризации", "Модем"];

    public async Task<ImportResultDto> ImportAsync(IFormFile file, bool commit)
    {
        var errors = new List<ImportRowError>();
        var name = file.FileName.ToLowerInvariant();
        if (!name.EndsWith(".xlsx") && !name.EndsWith(".csv"))
            return Fail("Неподдерживаемый формат файла. Разрешены только .xlsx и .csv.");

        List<Dictionary<string, string>> rows;
        try
        {
            rows = name.EndsWith(".xlsx") ? ReadXlsx(file) : ReadCsv(file);
        }
        catch (Exception ex)
        {
            return Fail($"Не удалось прочитать файл: {ex.Message}");
        }

        if (rows.Count == 0) return Fail("Файл не содержит строк с данными.");
        foreach (var h in RequiredHeaders)
            if (!rows[0].ContainsKey(h))
                errors.Add(new ImportRowError(0, h, $"Отсутствует обязательный столбец «{h}»."));
        if (errors.Count > 0)
            return new ImportResultDto(false, rows.Count, 0, errors, "Структура файла не соответствует шаблону.", null);

        var companies = await db.Companies.AsNoTracking().ToDictionaryAsync(c => c.Name.ToLower(), c => c.CompanyId);
        var models = await db.MachineModels.AsNoTracking().ToDictionaryAsync(m => m.Name.ToLower(), m => m.ModelId);
        var statuses = await db.MachineStatuses.AsNoTracking().ToDictionaryAsync(s => s.Name.ToLower(), s => s.StatusId);
        var connTypes = await db.ConnectionTypes.AsNoTracking().ToDictionaryAsync(c => c.Name.ToLower(), c => c.ConnectionTypeId);
        var modems = await db.Modems.AsNoTracking().ToDictionaryAsync(m => m.Imei, m => m.ModemId);
        var busyModems = await db.Machines.AsNoTracking().Where(m => m.ModemId != null && !m.IsDeleted).Select(m => m.ModemId!.Value).ToListAsync();
        var serials = (await db.Machines.AsNoTracking().Where(m => !m.IsDeleted).Select(m => m.SerialNumber).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var inventoryNumbers = (await db.Machines.AsNoTracking().Where(m => !m.IsDeleted).Select(m => m.InventoryNumber).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var fileSerials = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var fileInv = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var valid = new List<VendingMachine>();
        var today = DateTime.UtcNow.Date;

        for (var i = 0; i < rows.Count; i++)
        {
            var rowNo = i + 2; // первая строка - заголовки
            var r = rows[i];
            if (r.Values.All(string.IsNullOrWhiteSpace)) continue;

            string Get(string key) => r.GetValueOrDefault(key, "").Trim();

            foreach (var h in RequiredHeaders)
                if (string.IsNullOrWhiteSpace(Get(h)))
                    errors.Add(new ImportRowError(rowNo, h, "Поле обязательно для заполнения."));

            var companyName = Get("Компания").ToLower();
            if (companyName != "" && !companies.ContainsKey(companyName))
                errors.Add(new ImportRowError(rowNo, "Компания", $"Компания «{Get("Компания")}» не найдена в системе."));

            var modelName = Get("Модель").ToLower();
            if (modelName != "" && !models.ContainsKey(modelName))
                errors.Add(new ImportRowError(rowNo, "Модель", $"Модель «{Get("Модель")}» не найдена в системе."));

            var serial = Get("Серийный номер");
            if (serial != "")
            {
                if (!fileSerials.Add(serial)) errors.Add(new ImportRowError(rowNo, "Серийный номер", "Дублирование серийного номера в файле."));
                else if (serials.Contains(serial)) errors.Add(new ImportRowError(rowNo, "Серийный номер", "ТА с таким серийным номером уже существует."));
            }
            var inv = Get("Инвентарный номер");
            if (inv != "")
            {
                if (!fileInv.Add(inv)) errors.Add(new ImportRowError(rowNo, "Инвентарный номер", "Дублирование инвентарного номера в файле."));
                else if (inventoryNumbers.Contains(inv)) errors.Add(new ImportRowError(rowNo, "Инвентарный номер", "ТА с таким инвентарным номером уже существует."));
            }

            var mfg = ParseDate(Get("Дата изготовления"), rowNo, "Дата изготовления", errors);
            var com = ParseDate(Get("Дата ввода в эксплуатацию"), rowNo, "Дата ввода в эксплуатацию", errors);
            if (mfg is { } mfgDate && com is { } comDate && (comDate < mfgDate || comDate > today))
                errors.Add(new ImportRowError(rowNo, "Дата ввода в эксплуатацию",
                    $"Дата должна быть в диапазоне {mfgDate:dd.MM.yyyy} – {today:dd.MM.yyyy}."));

            int? hours = null;
            if (Get("Время обслуживания") != "")
            {
                if (!int.TryParse(Get("Время обслуживания"), out var h) || h is < 1 or > 20)
                    errors.Add(new ImportRowError(rowNo, "Время обслуживания", "Должно быть целым числом от 1 до 20."));
                else hours = h;
            }
            int? resource = null;
            if (Get("Ресурс") != "")
            {
                if (!int.TryParse(Get("Ресурс"), out var res) || res <= 0)
                    errors.Add(new ImportRowError(rowNo, "Ресурс", "Должно быть положительным числом."));
                else resource = res;
            }
            DateTime? lastVer = null;
            if (Get("Дата последней поверки") != "") lastVer = ParseDate(Get("Дата последней поверки"), rowNo, "Дата последней поверки", errors);
            int? interval = null;
            if (Get("Межповерочный интервал") != "")
            {
                if (!int.TryParse(Get("Межповерочный интервал"), out var it) || it <= 0)
                    errors.Add(new ImportRowError(rowNo, "Межповерочный интервал", "Должно быть положительным числом месяцев."));
                else interval = it;
            }
            if (interval is not null && lastVer is null)
                errors.Add(new ImportRowError(rowNo, "Дата последней поверки", "Для расчёта следующей поверки укажите дату последней поверки."));
            DateTime? nextService = null;
            if (Get("Дата следующего обслуживания") != "") nextService = ParseDate(Get("Дата следующего обслуживания"), rowNo, "Дата следующего обслуживания", errors);
            DateTime? invDate = null;
            if (Get("Дата инвентаризации") != "") invDate = ParseDate(Get("Дата инвентаризации"), rowNo, "Дата инвентаризации", errors);

            var statusName = Get("Статус").ToLower();
            var statusId = statusName == "" ? statuses.GetValueOrDefault("работает") : statuses.GetValueOrDefault(statusName);
            if (statusId == 0) errors.Add(new ImportRowError(rowNo, "Статус", $"Статус «{Get("Статус")}» не найден."));

            var connName = Get("Тип подключения").ToLower();
            var connId = connName == "" ? connTypes.GetValueOrDefault("ethernet") : connTypes.GetValueOrDefault(connName);
            if (connId == 0) errors.Add(new ImportRowError(rowNo, "Тип подключения", $"Тип подключения «{Get("Тип подключения")}» не найден."));

            int? modemId = null;
            var imei = Get("Модем");
            if (imei != "")
            {
                if (!modems.TryGetValue(imei, out var mid)) errors.Add(new ImportRowError(rowNo, "Модем", $"Модем с IMEI {imei} не найден."));
                else if (busyModems.Contains(mid)) errors.Add(new ImportRowError(rowNo, "Модем", $"Модем {imei} уже привязан к другому ТА."));
                else modemId = mid;
            }

            if (errors.Any(e => e.Row == rowNo)) continue;
            if (mfg is null || com is null || companyName == "" || modelName == "") continue;

            valid.Add(new VendingMachine
            {
                Name = Get("Название"),
                CompanyId = companies[companyName],
                ModelId = models[modelName],
                StatusId = statusId,
                ConnectionTypeId = connId,
                LocationAddress = Get("Адрес"),
                LocationPlace = Get("Место") is { Length: > 0 } p ? p : null,
                SerialNumber = serial,
                InventoryNumber = inv,
                ManufactureDate = mfg.Value,
                CommissionedDate = com.Value,
                CreatedDate = today,
                LastVerificationDate = lastVer,
                VerificationIntervalMonths = interval,
                ResourceHours = resource,
                NextServiceDate = nextService,
                ServiceDurationHours = hours ?? 2,
                InventoryDate = invDate,
                ModemId = modemId,
                CashBalance = 0
            });
        }

        if (errors.Count > 0)
            return new ImportResultDto(false, rows.Count, valid.Count, errors, $"Найдено ошибок: {errors.Count}. Данные не загружены.", null);

        if (!commit)
            return new ImportResultDto(true, rows.Count, valid.Count, errors, $"Проверка пройдена. Готово к загрузке: {valid.Count} ТА.", null);

        db.Machines.AddRange(valid);
        await db.SaveChangesAsync();
        var ids = valid.Select(v => v.MachineId).ToList();
        var created = await db.MachineDetails.AsNoTracking().Where(m => ids.Contains(m.MachineId)).ToListAsync();
        return new ImportResultDto(true, rows.Count, valid.Count, errors, $"Успешно загружено ТА: {valid.Count}.", created.Select(Map.Machine).ToList());
    }

    private static ImportResultDto Fail(string message) => new(false, 0, 0, [], message, null);

    private static DateTime? ParseDate(string value, int row, string field, List<ImportRowError> errors)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        foreach (var fmt in new[] { "dd.MM.yyyy", "d.M.yyyy", "yyyy-MM-dd", "dd/MM/yyyy" })
            if (DateTime.TryParseExact(value, fmt, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                return d.Date;
        errors.Add(new ImportRowError(row, field, $"Некорректная дата «{value}». Ожидается формат ДД.ММ.ГГГГ."));
        return null;
    }

    private static List<Dictionary<string, string>> ReadXlsx(IFormFile file)
    {
        using var stream = file.OpenReadStream();
        using var wb = new XLWorkbook(stream);
        var ws = wb.Worksheets.First();
        var headerRow = ws.FirstRowUsed();
        var headers = new List<string>();
        foreach (var cell in headerRow.CellsUsed()) headers.Add(cell.GetString().Trim());
        var rows = new List<Dictionary<string, string>>();
        foreach (var row in ws.RowsUsed().Skip(1))
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var c = 0; c < headers.Count; c++)
            {
                var cell = row.Cell(c + 1);
                var text = cell.DataType == XLDataType.DateTime ? cell.GetDateTime().ToString("dd.MM.yyyy") : cell.GetString().Trim();
                dict[headers[c]] = text;
            }
            rows.Add(dict);
        }
        return rows;
    }

    private static List<Dictionary<string, string>> ReadCsv(IFormFile file)
    {
        using var stream = file.OpenReadStream();
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var text = reader.ReadToEnd();
        var firstLine = text.Split('\n').FirstOrDefault() ?? "";
        var delimiter = firstLine.Contains(';') ? ";" : ",";
        using var stringReader = new StringReader(text);
        using var csv = new CsvReader(stringReader, new CsvHelper.Configuration.CsvConfiguration(CultureInfo.InvariantCulture)
        {
            Delimiter = delimiter,
            HeaderValidated = null,
            MissingFieldFound = null,
            BadDataFound = null
        });
        csv.Read();
        csv.ReadHeader();
        var headers = csv.HeaderRecord ?? [];
        var rows = new List<Dictionary<string, string>>();
        while (csv.Read())
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var h in headers) dict[h.Trim()] = csv.GetField(h)?.Trim() ?? "";
            rows.Add(dict);
        }
        return rows;
    }
}
