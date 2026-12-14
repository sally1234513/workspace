using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vending.Web.Models;
using Vending.Web.Services;

namespace Vending.Web.Controllers;

[Authorize]
public class CalendarController(ApiService api) : Controller
{
    public async Task<IActionResult> Index(string view = "month", string mode = "all", int? machineId = null, DateTime? date = null)
    {
        var today = DateTime.Today;
        var d = date?.Date ?? today;
        var vm = new CalendarViewModel { View = view, Mode = mode, MachineId = mode == "one" ? machineId : null, Date = d };

        var (from, to) = view switch
        {
            "week" => (MaintenanceHelpers.StartOfWeek(d), MaintenanceHelpers.StartOfWeek(d).AddDays(6)),
            "year" => (new DateTime(d.Year, 1, 1), new DateTime(d.Year, 12, 31)),
            _ => (new DateTime(d.Year, d.Month, 1).AddDays(-7), new DateTime(d.Year, d.Month, 1).AddMonths(1).AddDays(7))
        };

        var data = await api.GetCalendarAsync(from, to, vm.MachineId);
        vm.Machines = data.Machines;
        vm.Overdue = data.Overdue;
        vm.PlannedCount = data.Items.Count(e => e.State == "planned");
        vm.SoonCount = data.Items.Count(e => e.State == "soon");
        vm.OverdueCount = data.Overdue.Count;

        switch (view)
        {
            case "week":
                var start = MaintenanceHelpers.StartOfWeek(d);
                var byDate = data.Items.GroupBy(e => e.Date.Date).ToDictionary(g => g.Key, g => g.ToList());
                vm.Week = Enumerable.Range(0, 7).Select(i =>
                {
                    var day = start.AddDays(i);
                    return new DayCell { Date = day, Events = byDate.GetValueOrDefault(day, []) };
                }).ToList();
                break;
            case "year":
                vm.Year = Enumerable.Range(1, 12).Select(m => MaintenanceHelpers.BuildMonth(d.Year, m, data.Items)).ToList();
                break;
            default:
                vm.Month = MaintenanceHelpers.BuildMonth(d.Year, d.Month, data.Items);
                break;
        }
        return View(vm);
    }
}
