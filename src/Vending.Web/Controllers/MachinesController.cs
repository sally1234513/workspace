using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vending.Shared;
using Vending.Web.Models;
using Vending.Web.Services;

namespace Vending.Web.Controllers;

[Authorize]
public class MachinesController(ApiService api, IWebHostEnvironment env) : Controller
{
    public async Task<IActionResult> Index(string? search)
    {
        var result = await api.GetMachinesAsync(search);
        return View(new MachinesViewModel { Machines = result.Items.ToList(), Search = search });
    }

    /// <summary>Проверка файла (commit=false) и загрузка (commit=true). Возвращает JSON.</summary>
    [HttpPost]
    public async Task<IActionResult> Import(IFormFile? file, bool commit)
    {
        if (file is null || file.Length == 0)
            return Json(new ImportResultDto(false, 0, 0, [], "Файл не выбран.", null));
        try
        {
            return Json(await api.ImportAsync(file, commit));
        }
        catch (ApiException ex)
        {
            return Json(new ImportResultDto(false, 0, 0, [], ex.Message, null));
        }
    }

    /// <summary>Скачивание примера файла импорта.</summary>
    public IActionResult Sample(string type = "xlsx")
    {
        var name = type == "csv" ? "ТА_импорт_пример.csv" : "ТА_импорт_пример.xlsx";
        var path = Path.Combine(env.ContentRootPath, "..", "..", "import", name);
        if (!System.IO.File.Exists(path)) return NotFound();
        return PhysicalFile(Path.GetFullPath(path), type == "csv" ? "text/csv" : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name);
    }
}
