using OpenQA.Selenium;
using OpenQA.Selenium.Chrome;
using OpenQA.Selenium.Interactions;
using OpenQA.Selenium.Support.UI;

// =====================================================================================
//  Скриншоты веб-модуля франчайзера (реальный браузер Chrome, HTTPS).
//  Запуск: dotnet run --project tools/Vending.WebShots -- <папка>
//  Переменные: VENDING_WEB_URL, CHROME_BIN, CHROMEDRIVER_DIR, VENDING_IMPORT_DIR
// =====================================================================================

var outDir = Path.GetFullPath(args.Length > 0 ? args[0] : "screenshots/web");
Directory.CreateDirectory(outDir);
var baseUrl = (Environment.GetEnvironmentVariable("VENDING_WEB_URL") ?? "https://localhost:8443").TrimEnd('/');
var importDir = Environment.GetEnvironmentVariable("VENDING_IMPORT_DIR")
                ?? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "import"));

var options = new ChromeOptions();
options.AddArgument("--headless=new");
options.AddArgument("--ignore-certificate-errors");
options.AddArgument("--no-sandbox");
options.AddArgument("--disable-dev-shm-usage");
options.AddArgument("--window-size=1600,1000");
options.AddArgument("--lang=ru-RU");
options.AddArgument("--accept-lang=ru-RU");
options.AddArgument("--hide-scrollbars");
var chromeBin = Environment.GetEnvironmentVariable("CHROME_BIN");
if (!string.IsNullOrWhiteSpace(chromeBin)) options.BinaryLocation = chromeBin;

var driverDir = Environment.GetEnvironmentVariable("CHROMEDRIVER_DIR");
using var driver = string.IsNullOrWhiteSpace(driverDir) ? new ChromeDriver(options) : new ChromeDriver(driverDir, options);
var wait = new WebDriverWait(driver, TimeSpan.FromSeconds(25));
var js = (IJavaScriptExecutor)driver;

void Shot(string name)
{
    Thread.Sleep(500);
    ((ITakesScreenshot)driver).GetScreenshot().SaveAsFile(Path.Combine(outDir, name + ".png"));
    Console.WriteLine("  + " + name + ".png");
}
void Open(string path) => driver.Navigate().GoToUrl(baseUrl + path);
IWebElement Find(By by) => wait.Until(d => d.FindElement(by));
void Click(By by) { var el = Find(by); js.ExecuteScript("arguments[0].scrollIntoView({block:'center'})", el); try { el.Click(); } catch { js.ExecuteScript("arguments[0].click()", el); } }

// 1. Вход
Open("/Account/Login");
Shot("01_Веб_Вход");
driver.FindElement(By.Id("email")).SendKeys("admin@vendset.ru");
driver.FindElement(By.Id("password")).SendKeys("Password123!");
driver.FindElement(By.Id("loginBtn")).Click();
wait.Until(d => d.FindElements(By.Id("machinesTable")).Count > 0);
Shot("02_Веб_ТА");

// 2. Импорт: ошибки
driver.FindElement(By.Id("importFile")).SendKeys(Path.Combine(importDir, "ТА_импорт_с_ошибками.csv"));
Click(By.Id("btnCheck"));
Find(By.Id("importErrors"));
Shot("03_Веб_Импорт_ошибки");

// 3. Импорт: корректный файл
driver.FindElement(By.Id("importFile")).SendKeys(Path.Combine(importDir, "ТА_импорт_пример.xlsx"));
Click(By.Id("btnCheck"));
Find(By.Id("importOk"));
Shot("04_Веб_Импорт_проверка");
Click(By.Id("btnUpload"));
wait.Until(d => d.FindElement(By.Id("machinesTable")).Text.Contains("ТА-101"));
Shot("05_Веб_Импорт_загружено");

// 4. Календарь
Open("/Calendar?view=month");
Find(By.Id("calMonth"));
Shot("06_Веб_Календарь_месяц");
var ev = driver.FindElements(By.CssSelector(".cal-event")).FirstOrDefault();
if (ev != null)
{
    new Actions(driver).MoveToElement(ev).Perform();
    wait.Until(d => d.FindElements(By.CssSelector(".popover")).Count > 0);
    Shot("07_Веб_Календарь_подсказка");
}
Open("/Calendar?view=year");
Find(By.Id("calYear"));
Shot("08_Веб_Календарь_год");
Open("/Calendar?view=week");
Find(By.Id("calWeek"));
Shot("09_Веб_Календарь_неделя");
Open("/Calendar?view=month&mode=one&machineId=1");
Find(By.Id("machineSelect"));
Shot("10_Веб_Календарь_один_ТА");

// 5. График работ
Open("/Schedule?view=week");
Find(By.Id("weekView"));
Shot("11_Веб_График_неделя");
Click(By.Id("btnGenerate"));
Find(By.Id("scheduleMessage"));
Shot("12_Веб_График_заявки_сформированы");
Click(By.Id("btnAssignWeek"));
Find(By.Id("scheduleMessage"));
Shot("13_Веб_График_распределен");
Open("/Schedule?view=day");
Find(By.Id("dayView"));
Shot("14_Веб_График_день");

// drag-and-drop
var card = driver.FindElements(By.CssSelector("#dayView .order-card")).FirstOrDefault();
if (card != null)
{
    var id = card.GetAttribute("data-id");
    var zone = driver.FindElements(By.CssSelector("#dayView .drop-zone")).Last();
    var eng = zone.GetAttribute("data-engineer");
    js.ExecuteScript(@"
        const card = document.querySelector('.order-card[data-id=""' + arguments[0] + '""]');
        const zone = document.querySelector('#dayView .drop-zone[data-engineer=""' + arguments[1] + '""]');
        const dt = new DataTransfer(); dt.setData('text/plain', card.dataset.id);
        zone.dispatchEvent(new DragEvent('dragover', { bubbles: true, cancelable: true, dataTransfer: dt }));
        zone.dispatchEvent(new DragEvent('drop', { bubbles: true, cancelable: true, dataTransfer: dt }));", id, eng);
    wait.Until(d => d.FindElements(By.CssSelector($"#dayView .drop-zone[data-engineer='{eng}'] .order-card[data-id='{id}']")).Count > 0);
    Shot("15_Веб_График_перетаскивание");
}

// аварийная заявка
Click(By.Id("btnEmergency"));
wait.Until(d => d.FindElement(By.Id("emergencyModal")).Displayed);
Shot("16_Веб_Авария_форма");
Click(By.Id("btnCreateEmergency"));
Find(By.Id("scheduleMessage"));
Shot("17_Веб_Авария_назначена");

// «Сформировать»
Open("/Schedule?view=day");
Click(By.Id("btnCommit"));
Find(By.Id("scheduleMessage"));
Shot("18_Веб_Сформировать");

// 6. Английский язык
Click(By.Id("langBtn"));
driver.FindElement(By.LinkText("English")).Click();
wait.Until(d => d.FindElement(By.CssSelector(".navbar-nav")).Text.Contains("Work schedule"));
Open("/Schedule?view=week");
Find(By.Id("weekView"));
Shot("19_Веб_График_EN");
Open("/Calendar?view=month");
Find(By.Id("calMonth"));
Shot("20_Веб_Календарь_EN");

Console.WriteLine("Готово: " + outDir);
