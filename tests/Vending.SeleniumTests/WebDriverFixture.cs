using OpenQA.Selenium;
using OpenQA.Selenium.Chrome;
using OpenQA.Selenium.Support.UI;
using Xunit;

namespace Vending.SeleniumTests;

/// <summary>
/// Общая настройка браузера для UI-тестов личного кабинета франчайзи (веб-модуль).
/// Адрес приложения: переменная окружения VENDING_WEB_URL (по умолчанию https://localhost:8443).
/// Каталог chromedriver: переменная окружения CHROMEDRIVER_DIR (если не задана - Selenium Manager).
/// </summary>
public class WebDriverFixture : IDisposable
{
    public IWebDriver Driver { get; }
    public WebDriverWait Wait { get; }
    public string BaseUrl { get; } = Environment.GetEnvironmentVariable("VENDING_WEB_URL") ?? "https://localhost:8443";
    public string Login { get; } = Environment.GetEnvironmentVariable("VENDING_LOGIN") ?? "admin@vendset.ru";
    public string Password { get; } = Environment.GetEnvironmentVariable("VENDING_PASSWORD") ?? "Password123!";
    public string ImportDir { get; } = Environment.GetEnvironmentVariable("VENDING_IMPORT_DIR")
                                         ?? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "import"));

    public WebDriverFixture()
    {
        var options = ChromeOptions();
        var dir = Environment.GetEnvironmentVariable("CHROMEDRIVER_DIR");
        Driver = string.IsNullOrWhiteSpace(dir) ? new ChromeDriver(options) : new ChromeDriver(dir, options);
        Driver.Manage().Timeouts().ImplicitWait = TimeSpan.FromSeconds(2);
        Wait = new WebDriverWait(Driver, TimeSpan.FromSeconds(20));
    }

    public static ChromeOptions ChromeOptions()
    {
        var options = new ChromeOptions();
        options.AddArgument("--headless=new");
        options.AddArgument("--ignore-certificate-errors");
        options.AddArgument("--no-sandbox");
        options.AddArgument("--disable-dev-shm-usage");
        options.AddArgument("--window-size=1600,1000");
        options.AddArgument("--lang=ru-RU");
        options.AddArgument("--accept-lang=ru-RU");
        // Путь к браузеру (если Chrome установлен нестандартно)
        var chromeBin = Environment.GetEnvironmentVariable("CHROME_BIN");
        if (!string.IsNullOrWhiteSpace(chromeBin)) options.BinaryLocation = chromeBin;
        return options;
    }

    public void Open(string path) => Driver.Navigate().GoToUrl(BaseUrl.TrimEnd('/') + path);

    public void SignIn()
    {
        Open("/Account/Login");
        Wait.Until(d => d.FindElements(By.Id("email")).Count > 0);
        Driver.FindElement(By.Id("email")).Clear();
        Driver.FindElement(By.Id("email")).SendKeys(Login);
        Driver.FindElement(By.Id("password")).SendKeys(Password);
        Driver.FindElement(By.Id("loginBtn")).Click();
        Wait.Until(d => d.FindElements(By.Id("machinesTable")).Count > 0);
    }

    public IWebElement Find(By by) => Wait.Until(d => d.FindElement(by));

    public void Dispose()
    {
        try { Driver.Quit(); } catch { /* ignore */ }
        Driver.Dispose();
    }
}

[CollectionDefinition("web")]
public class WebCollection : ICollectionFixture<WebDriverFixture> { }
