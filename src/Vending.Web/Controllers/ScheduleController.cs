using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vending.Shared;
using Vending.Web.Models;
using Vending.Web.Services;

namespace Vending.Web.Controllers;

[Authorize]
public class ScheduleController(ApiService api) : Controller
{
    private async Task<ScheduleViewModel> BuildAsync(string view, DateTime date, int? engineerId)
    {
        var vm = new ScheduleViewModel { View = view, Date = date.Date, EngineerId = engineerId, Message = TempData["Message"] as string };
        var from = view == "day" ? date.Date : MaintenanceHelpers.StartOfWeek(date);
        var to = view == "day" ? date.Date : from.AddDays(6);
        vm.Data = await api.GetScheduleAsync(from, to);
        if (engineerId is > 0)
            vm.Data = vm.Data with { Engineers = vm.Data.Engineers.Where(e => e.UserId == engineerId).ToList() };
        vm.Warnings = vm.Data.Warnings.ToList();
        vm.Machines = (await api.GetMachinesAsync()).Items.Where(m => m.StatusCode != "service").ToList();
        return vm;
    }

    public async Task<IActionResult> Index(string view = "week", DateTime? date = null, int? engineerId = null) =>
        View(await BuildAsync(view, date ?? DateTime.Today, engineerId));

    // После каждой операции - перенаправление (Post-Redirect-Get), сообщение передаётся через TempData
    private IActionResult Back(string view, DateTime date, int? engineerId, string message)
    {
        TempData["Message"] = message;
        return RedirectToAction(nameof(Index), new { view, date = date.ToString("yyyy-MM-dd"), engineerId });
    }

    [HttpPost]
    public async Task<IActionResult> Generate(DateTime date, string view, int? engineerId)
    {
        var r = await api.GenerateAsync(date);
        return Back(view, date, engineerId, $"Сформировано новых заявок: {r.Created}");
    }

    [HttpPost]
    public async Task<IActionResult> AssignDay(DateTime date, string view, int? engineerId)
    {
        var r = await api.AssignDayAsync(date);
        return Back("day", date, engineerId, $"Назначено: {r.Assigned}, перенесено: {r.Moved}, без исполнителя: {r.Unassigned}");
    }

    [HttpPost]
    public async Task<IActionResult> AssignWeek(DateTime date, string view, int? engineerId)
    {
        var r = await api.AssignWeekAsync(date);
        return Back("week", date, engineerId, $"Назначено: {r.Assigned}, перенесено: {r.Moved}, без исполнителя: {r.Unassigned}");
    }

    [HttpPost]
    public async Task<IActionResult> Commit(DateTime date, string view, int? engineerId)
    {
        var r = await api.CommitAsync(date);
        return Back(view, date, engineerId, $"Переведено в работу: {r.Updated} заявок. Статус ТА: «В ремонте/на обслуживании».");
    }

    [HttpPost]
    public async Task<IActionResult> Emergency(int machineId, string description, DateTime date, string view, int? engineerId)
    {
        var types = await api.GetTypesAsync();
        var emergency = types.First(t => t.Extra == "emergency").Id;
        var r = await api.CreateOrderAsync(new WorkOrderCreateDto(machineId, emergency, 1, DateTime.Today, null, description));
        var msg = $"Аварийная заявка {r.Order.Number} назначена: {r.Order.EngineerName ?? "исполнитель не найден"}";
        return Back(view, date, engineerId, msg);
    }

    /// <summary>Переназначение заявки (drag-and-drop).</summary>
    [HttpPost]
    public async Task<IActionResult> Assign([FromBody] AssignRequest request)
    {
        try
        {
            var r = await api.AssignOrderAsync(request.WorkOrderId, new WorkOrderAssignDto(request.EngineerId, request.Date, null));
            return Json(new { ok = true, warnings = r.Warnings, order = r.Order });
        }
        catch (ApiException ex)
        {
            return Json(new { ok = false, warnings = new[] { ex.Message } });
        }
    }

    [HttpPost]
    public async Task<IActionResult> Status(int id, string code, string? comment, DateTime date, string view, int? engineerId)
    {
        await api.SetStatusAsync(id, code, comment);
        return Back(view, date, engineerId, "Статус заявки изменён");
    }
}

public record AssignRequest(int WorkOrderId, int? EngineerId, DateTime? Date);
