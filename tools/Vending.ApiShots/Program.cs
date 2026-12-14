using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using OpenQA.Selenium;
using OpenQA.Selenium.Chrome;
using OpenQA.Selenium.Support.UI;

// =====================================================================================
//  Скриншоты REST API (Swagger UI, реальные ответы сервера) и примера экспорта данных.
//  Запуск: dotnet run --project tools/Vending.ApiShots -- [папка]
//  Переменные: VENDING_API_URL, CHROME_BIN, CHROMEDRIVER_DIR
// =====================================================================================

var root = FindRoot();
var outDir = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine(root, "screenshots", "api"));
Directory.CreateDirectory(outDir);
var apiUrl = (Environment.GetEnvironmentVariable("VENDING_API_URL") ?? "http://localhost:5080").TrimEnd('/');

// 1. Получаем реальные данные из API (авторизация JWT)
string token;
string monitorJson;
string machineJson;
using (var http = new HttpClient { BaseAddress = new Uri(apiUrl) })
{
    var login = await http.PostAsync("/api/auth/login",
        new StringContent(JsonSerializer.Serialize(new { email = "admin@vendset.ru", password = "Password123!" }),
            Encoding.UTF8, "application/json"));
    login.EnsureSuccessStatusCode();
    using var doc = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
    token = doc.RootElement.GetProperty("accessToken").GetString()!;

    http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    monitorJson = await http.GetStringAsync("/api/monitor/machines?state=broken");
    machineJson = await http.GetStringAsync("/api/machines/1");
}

// 2. Готовим HTML-страницы с ответами API для показа в браузере
var tmp = Path.Combine(Path.GetTempPath(), "vending-api-shots");
Directory.CreateDirectory(tmp);
var pretty = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
string Page(string title, string body) => $@"<!DOCTYPE html><html lang=""ru""><head><meta charset=""utf-8"">
<style>body{{font-family:'DejaVu Sans',Arial,sans-serif;margin:0;background:#0F172A;color:#E2E8F0}}
header{{background:#1E293B;padding:14px 22px;font-size:18px;font-weight:bold;border-bottom:2px solid #2563EB}}
header span{{color:#93C5FD;font-weight:normal;font-size:14px;margin-left:14px}}
pre{{margin:0;padding:18px 22px;font-family:'DejaVu Sans Mono',Consolas,monospace;font-size:13px;line-height:1.45;white-space:pre-wrap}}
b{{color:#FBBF24}}</style></head><body><header>{title}</header><pre>{body}</pre></body></html>";

var monitorPage = Path.Combine(tmp, "monitor.html");
File.WriteAllText(monitorPage, Page("GET /api/monitor/machines?state=broken",
    "<b>Authorization: Bearer " + token[..24] + "…</b>\n\n" + System.Net.WebUtility.HtmlEncode(
        JsonSerializer.Serialize(JsonDocument.Parse(monitorJson).RootElement, pretty))));

var machinePage = Path.Combine(tmp, "machine.html");
File.WriteAllText(machinePage, Page("GET /api/machines/1",
    "<b>Authorization: Bearer " + token[..24] + "…</b>\n\n" + System.Net.WebUtility.HtmlEncode(
        JsonSerializer.Serialize(JsonDocument.Parse(machineJson).RootElement, pretty))));

// 3. Браузер
var options = new ChromeOptions();
options.AddArgument("--headless=new");
options.AddArgument("--ignore-certificate-errors");
options.AddArgument("--no-sandbox");
options.AddArgument("--disable-dev-shm-usage");
options.AddArgument("--window-size=1600,1000");
options.AddArgument("--lang=ru-RU");
options.AddArgument("--hide-scrollbars");
var chromeBin = Environment.GetEnvironmentVariable("CHROME_BIN");
if (!string.IsNullOrWhiteSpace(chromeBin)) options.BinaryLocation = chromeBin;
var driverDir = Environment.GetEnvironmentVariable("CHROMEDRIVER_DIR");
using var driver = string.IsNullOrWhiteSpace(driverDir) ? new ChromeDriver(options) : new ChromeDriver(driverDir, options);
var wait = new WebDriverWait(driver, TimeSpan.FromSeconds(30));
var js = (IJavaScriptExecutor)driver;

void Shot(string name)
{
    Thread.Sleep(700);
    ((ITakesScreenshot)driver).GetScreenshot().SaveAsFile(Path.Combine(outDir, name + ".png"));
    Console.WriteLine("  + " + name + ".png");
}

// Swagger UI
driver.Navigate().GoToUrl(apiUrl + "/swagger/index.html");
wait.Until(d => d.FindElements(By.CssSelector(".swagger-ui .opblock-tag")).Count > 0);
Shot("01_API_Swagger_UI");

// Прокручиваем к разделу «Торговые автоматы» (теги в Swagger UI раскрыты по умолчанию)
var machinesTag = driver.FindElements(By.CssSelector(".swagger-ui .opblock-tag"))
    .FirstOrDefault(t => t.Text.StartsWith("Торговые автоматы", StringComparison.OrdinalIgnoreCase));
wait.Until(d => d.FindElements(By.CssSelector(".swagger-ui .opblock")).Count > 0);
if (machinesTag is not null) js.ExecuteScript("arguments[0].scrollIntoView({block:'start'})", machinesTag);
Shot("02_API_Swagger_эндпоинты");

// Ответы API
driver.Navigate().GoToUrl("file://" + monitorPage);
Shot("03_API_Монитор_ТА_JSON");
driver.Navigate().GoToUrl("file://" + machinePage);
Shot("04_API_Карточка_ТА_JSON");

// Пример экспорта списка ТА в HTML
var exportHtml = Path.Combine(root, "docs", "export_samples", "machines.html");
if (File.Exists(exportHtml))
{
    driver.Navigate().GoToUrl("file://" + exportHtml);
    Shot("05_Экспорт_ТА_HTML");
}

Console.WriteLine("Готово: " + outDir);

string FindRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "VendingSystem.sln"))) dir = dir.Parent;
    return dir?.FullName ?? Directory.GetCurrentDirectory();
}
