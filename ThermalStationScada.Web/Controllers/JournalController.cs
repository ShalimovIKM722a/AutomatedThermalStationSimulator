using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThermalStationScada.Web.Data;
using ThermalStationScada.Web.Security;
using System.Text;

namespace ThermalStationScada.Web.Controllers;

[Authorize(Roles = AppRoles.Admin)]
public class JournalController : Controller
{
    private readonly ApplicationDbContext _db;

    public JournalController(ApplicationDbContext db)
    {
        _db = db;
    }

    public IActionResult Index()
    {
        List<LoginEvent> events = _db.LoginEvents
            .OrderByDescending(e => e.Id)
            .Take(100)
            .ToList();

        return View(events);
    }

    [HttpGet]
    public IActionResult ExportCsv()
    {
        List<LoginEvent> events = _db.LoginEvents
            .OrderByDescending(e => e.Id)
            .Take(100)
            .ToList();

        var csv = new StringBuilder();

        csv.AppendLine("ID;Час;Користувач;Результат;IP-адреса");

        foreach (var s in events)
        {
            csv.AppendLine(
                $"{s.Id};" +
                $"{s.TimeUtc.ToLocalTime():dd.MM.yyyy HH:mm:ss};" +
                $"{s.UserName};" +
                $"{s.Result};" +
                $"{s.IpAddress}"
            );
        }

        byte[] fileBytes = Encoding.UTF8.GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(csv.ToString()))
            .ToArray();

        return File(
            fileBytes,
            "text/csv",
            $"LoginJournal_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
        );
    }
}
