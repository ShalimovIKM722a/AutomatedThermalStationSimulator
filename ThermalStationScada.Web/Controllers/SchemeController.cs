using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text;
using ThermalStationScada.Web.Data;
using ThermalStationScada.Web.Services;
namespace ThermalStationScada.Web.Controllers;


[Authorize]
public class SchemeController : Controller
{
    private readonly LiveValuesCache
        _cache;
    private readonly ActuatorStateCache _actuatorCache;
    private readonly SchemeConfigService _scheme;
    private readonly ApplicationDbContext _db;
    private readonly MqttListener _mqtt;
    public SchemeController(LiveValuesCache cache, ActuatorStateCache actuatorCache, SchemeConfigService
    scheme, ApplicationDbContext db, MqttListener mqtt)
    {
        _mqtt = mqtt;
        _cache = cache;
        _scheme = scheme;
        _db = db;
        _actuatorCache = actuatorCache;
    }
    public IActionResult Index()
    {
        ViewBag.Actuators = _scheme.GetActuators();
        return View(_scheme.GetSensors());
    }
    [HttpGet]
    public IActionResult Current()
    {
        return Json(_cache.GetAll());
    }

    [HttpPost]
    [Authorize(Policy = "CanReadSavings")]
    public async Task<IActionResult> Save()
    {
        string userName = User.Identity?.Name ?? "unknown";
        foreach (var sensor in _cache.GetAll())
        {
            _db.SensorSamples.Add(new SensorSample
            {
                Topic = sensor.Topic,
                Value = sensor.Value,
                Unit = sensor.Unit,
                MeasuredAtUtc = sensor.MeasuredAtUtc,
                SavedBy = userName
            });
        }

        await _db.SaveChangesAsync();

        return RedirectToAction("History");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "CanReadSavings")]
    public async Task<IActionResult> Command(string actuator, string command)
    {
        string[] actuators = { "FuelCombustion", "WaterFlowValve" };
        string[] commands = { "on", "off", "auto" };

        if (!actuators.Contains(actuator) || !commands.Contains(command))
        {
            return BadRequest();
        }

        TempData["Message"] = await _mqtt.SendCommandAsync(actuator, command)
            ? $"Команду надіслано: {actuator} -> {command}"
            : "Немає зв’язку з MQTT-брокером.";

        return RedirectToAction("Index");
    }

    [HttpGet]
    public IActionResult Actuators()
    {
        return Json(_actuatorCache.GetAll());
    }


    public async Task<IActionResult> History()
    {
        var samples = await _db.SensorSamples.OrderByDescending(s => s.Id)
                                             .Take(50)
                                             .ToListAsync();

        return View(samples);
    }


    [HttpGet]
    [Authorize(Policy = "CanReadSavings")]
    public async Task<IActionResult> ExportCsv()
    {
        var samples = await _db.SensorSamples
            .OrderByDescending(s => s.Id)
            .Take(50)
            .ToListAsync();

        var csv = new StringBuilder();

        csv.AppendLine("ID;Час вимірювання;Датчик;Значення;Одиниця;Користувач");

        foreach (var s in samples)
        {
            csv.AppendLine(
                $"{s.Id};" +
                $"{s.MeasuredAtUtc.ToLocalTime():dd.MM.yyyy HH:mm:ss};" +
                $"{s.Topic};" +
                $"{s.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)};" +
                $"{s.Unit};" +
                $"{s.SavedBy}"
            );
        }

        byte[] fileBytes = Encoding.UTF8.GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(csv.ToString()))
            .ToArray();

        return File(
            fileBytes,
            "text/csv",
            $"SensorHistory_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
        );
    }
}