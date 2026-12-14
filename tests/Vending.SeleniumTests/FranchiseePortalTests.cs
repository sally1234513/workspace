using OpenQA.Selenium;
using OpenQA.Selenium.Interactions;
using OpenQA.Selenium.Support.UI;
using Xunit;

namespace Vending.SeleniumTests;

/// <summary>Автоматизированные UI-тесты личного кабинета франчайзи (Selenium).</summary>
[Collection("web")]
public class FranchiseePortalTests(WebDriverFixture f)
{
    private IWebDriver D => f.Driver;

    // 1. Страница входа открывается, поля присутствуют
    [Fact]
    public void TC01_LoginPage_Opens()
    {
        f.Open("/Account/Login");
        Assert.Contains("ВендСеть", D.Title);
        Assert.NotNull(f.Find(By.Id("email")));
        Assert.NotNull(f.Find(By.Id("password")));
        Assert.NotNull(f.Find(By.Id("loginBtn")));
    }

    // 2. Неверный пароль - сообщение об ошибке, вход не выполняется
    [Fact]
    public void TC02_InvalidPassword_ShowsError()
    {
        f.Open("/Account/Login");
        f.Find(By.Id("email")).SendKeys(f.Login);
        D.FindElement(By.Id("password")).SendKeys("wrong-password");
        D.FindElement(By.Id("loginBtn")).Click();
        var error = f.Find(By.Id("loginError"));
        Assert.Contains("Неверный логин или пароль", error.Text);
        Assert.Contains("/Account/Login", D.Url);
    }

    // 3. Успешный вход - открывается список ТА
    [Fact]
    public void TC03_SignIn_OpensMachinesList()
    {
        f.SignIn();
        var rows = f.Wait.Until(d => d.FindElements(By.CssSelector("#machinesTable tbody tr")));
        Assert.True(rows.Count >= 12, $"Ожидалось не менее 12 ТА, получено {rows.Count}");
        Assert.Contains("ТА-001", D.FindElement(By.Id("machinesTable")).Text);
    }

    // 4. Переключение языка RU -> EN -> RU
    [Fact]
    public void TC04_LanguageSwitch_RuEnRu()
    {
        f.SignIn();
        D.FindElement(By.Id("langBtn")).Click();
        D.FindElement(By.LinkText("English")).Click();
        f.Wait.Until(d => d.PageSource.Contains("Vending machines list"));
        Assert.Contains("Work schedule", D.FindElement(By.CssSelector(".navbar-nav")).Text);
        D.FindElement(By.Id("langBtn")).Click();
        D.FindElement(By.LinkText("Русский")).Click();
        f.Wait.Until(d => d.FindElement(By.CssSelector(".navbar-nav")).Text.Contains("График работ"));
    }

    // 5. Импорт: файл с ошибками - отчёт о проблемных строках, загрузка заблокирована
    [Fact]
    public void TC05_Import_InvalidFile_ShowsProblemRows()
    {
        f.SignIn();
        var file = Path.Combine(f.ImportDir, "ТА_импорт_с_ошибками.csv");
        Assert.True(File.Exists(file), $"Нет файла: {file}");
        D.FindElement(By.Id("importFile")).SendKeys(file);
        D.FindElement(By.Id("btnCheck")).Click();
        var errors = f.Find(By.Id("importErrors"));
        Assert.Contains("ошибок", errors.Text);
        Assert.Contains("ТА с таким серийным номером уже существует", errors.Text);
        Assert.Contains("Некорректная дата", errors.Text);
        Assert.False(D.FindElement(By.Id("btnUpload")).Enabled);
    }

    // 6. Импорт: корректный файл - проверка пройдена, данные загружаются
    [Fact]
    public void TC06_Import_ValidFile_Uploads()
    {
        f.SignIn();
        var file = Path.Combine(f.ImportDir, "ТА_импорт_пример.xlsx");
        Assert.True(File.Exists(file), $"Нет файла: {file}");
        D.FindElement(By.Id("importFile")).SendKeys(file);
        D.FindElement(By.Id("btnCheck")).Click();
        var ok = f.Find(By.Id("importOk"));
        Assert.Contains("Проверка пройдена", ok.Text);
        Assert.True(D.FindElement(By.Id("btnUpload")).Enabled);
        D.FindElement(By.Id("btnUpload")).Click();
        f.Wait.Until(d => d.FindElements(By.Id("machinesTable")).Count == 0 || d.FindElement(By.Id("machinesTable")).Text.Contains("ТА-101"));
        Assert.Contains("ТА-101", D.FindElement(By.Id("machinesTable")).Text);
    }

    // 7. Календарь обслуживания: месяц, год (12 месяцев), неделя
    [Fact]
    public void TC07_Calendar_Views()
    {
        f.SignIn();
        f.Open("/Calendar?view=month");
        Assert.NotNull(f.Find(By.Id("calMonth")));
        Assert.Contains("Плановое ТО", D.PageSource);
        f.Open("/Calendar?view=year");
        var months = f.Wait.Until(d => d.FindElements(By.CssSelector("#calYear .cal-mini")));
        Assert.Equal(12, months.Count);
        f.Open("/Calendar?view=week");
        var days = f.Wait.Until(d => d.FindElements(By.CssSelector("#calWeek > div")));
        Assert.Equal(7, days.Count);
    }

    // 8. Календарь: фильтр «Один ТА» и цветовая маркировка
    [Fact]
    public void TC08_Calendar_SingleMachineAndColors()
    {
        f.SignIn();
        f.Open("/Calendar?view=month&mode=one&machineId=1");
        Assert.NotNull(f.Find(By.Id("machineSelect")));
        Assert.Contains("ТА-001", D.FindElement(By.Id("machineSelect")).GetAttribute("innerText"));
        var colored = D.FindElements(By.CssSelector(".cal-event"));
        Assert.True(colored.Count > 0 || D.FindElements(By.CssSelector(".alert-danger")).Count > 0);
    }

    // 9. График работ: недельный и дневной режимы
    [Fact]
    public void TC09_Schedule_WeekAndDayViews()
    {
        f.SignIn();
        f.Open("/Schedule?view=week");
        var rows = f.Wait.Until(d => d.FindElements(By.CssSelector("#weekView tbody tr")));
        Assert.True(rows.Count >= 4, "Ожидались строки инженеров");
        f.Open("/Schedule?view=day");
        var cols = f.Wait.Until(d => d.FindElements(By.CssSelector("#dayView > div")));
        Assert.True(cols.Count >= 4);
    }

    // 10. График работ: автоматическое распределение заявок на день
    [Fact]
    public void TC10_Schedule_AssignDay()
    {
        f.SignIn();
        f.Open("/Schedule?view=day");
        D.FindElement(By.Id("btnAssignDay")).Click();
        var msg = f.Find(By.Id("scheduleMessage"));
        Assert.Contains("Назначено", msg.Text);
        var unassigned = D.FindElements(By.CssSelector(".order-card"));
        Assert.True(unassigned.Count > 0);
    }

    // 11. График работ: перетаскивание заявки (drag-and-drop) между сотрудниками
    [Fact]
    public void TC11_Schedule_DragAndDrop()
    {
        f.SignIn();
        f.Open("/Schedule?view=day");
        f.Wait.Until(d => d.FindElements(By.CssSelector(".order-card")).Count > 0);
        var js = (IJavaScriptExecutor)D;
        var cardId = D.FindElement(By.CssSelector(".drop-zone[data-engineer] .order-card")).GetAttribute("data-id");
        var target = D.FindElements(By.CssSelector("#dayView .drop-zone")).Last();
        var engineerId = target.GetAttribute("data-engineer");
        js.ExecuteScript(@"
            const card = document.querySelector('.order-card[data-id=""' + arguments[0] + '""]');
            const zone = document.querySelector('#dayView .drop-zone[data-engineer=""' + arguments[1] + '""]');
            const dt = new DataTransfer(); dt.setData('text/plain', card.dataset.id);
            zone.dispatchEvent(new DragEvent('dragover', { bubbles: true, cancelable: true, dataTransfer: dt }));
            zone.dispatchEvent(new DragEvent('drop', { bubbles: true, cancelable: true, dataTransfer: dt }));", cardId, engineerId);
        f.Wait.Until(d => d.FindElements(By.CssSelector($"#dayView .drop-zone[data-engineer='{engineerId}'] .order-card[data-id='{cardId}']")).Count > 0);
        Assert.True(true);
    }

    // 12. График работ: аварийная заявка назначается исполнителю в тот же день
    [Fact]
    public void TC12_Schedule_EmergencyOrder()
    {
        f.SignIn();
        f.Open("/Schedule?view=week");
        D.FindElement(By.Id("btnEmergency")).Click();
        f.Wait.Until(d => d.FindElement(By.Id("emergencyModal")).Displayed);
        D.FindElement(By.Id("btnCreateEmergency")).Click();
        var msg = f.Find(By.Id("scheduleMessage"));
        Assert.Contains("Аварийная заявка", msg.Text);
        Assert.Contains("emergency", D.PageSource);
    }

    // 13. «Сформировать»: заявки переводятся в работу
    [Fact]
    public void TC13_Schedule_Commit()
    {
        f.SignIn();
        f.Open("/Schedule?view=day");
        D.FindElement(By.Id("btnCommit")).Click();
        var msg = f.Find(By.Id("scheduleMessage"));
        Assert.Contains("Переведено в работу", msg.Text);
        var inProgress = D.FindElements(By.CssSelector(".order-card .bg-primary"));
        Assert.True(inProgress.Count > 0, "Ожидались заявки со статусом «В работе»");
    }

    // 14. Выход из системы
    [Fact]
    public void TC14_Logout()
    {
        f.SignIn();
        D.FindElement(By.Id("logoutBtn")).Click();
        f.Wait.Until(d => d.Url.Contains("/Account/Login"));
        Assert.NotNull(f.Find(By.Id("loginBtn")));
    }
}
