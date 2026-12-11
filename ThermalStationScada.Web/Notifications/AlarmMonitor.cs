using Models.Entities;
using ThermalStationScada.Web.Services;

namespace ThermalStationScada.Web.Notifications
{
    public class AlarmMonitor
    {
        private static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(1);
        private readonly SchemeConfigService _scheme;
        private readonly NotificationService _notifications;
        private readonly Dictionary<string, AlarmState> _states =
        new Dictionary<string, AlarmState>();
        private readonly object _lock = new object();
        public AlarmMonitor(SchemeConfigService scheme,
        NotificationService notifications)
        {
            _scheme = scheme;
            _notifications = notifications;
        }
        public async Task CheckAsync(SensorReading reading)
        {
            SensorView? sensor = FindSensor(reading.Topic);
            if (sensor == null)
            {
                return;
            }
            string? message = null;
            lock (_lock)
            {
                AlarmState state = GetState(reading.Topic);
                bool exceeded = reading.Value > sensor.Max;
                string time = DateTime.Now.ToString("HH:mm:ss");
                if (exceeded)
                {
                    state.Active = true;
                    DateTime now = DateTime.UtcNow;
                    if (!state.AlarmSent && now - state.LastAlarmSentUtc >= Cooldown)
                    {
                        state.AlarmSent = true;
                        state.LastAlarmSentUtc = now;
                        message = "АВАРІЯ " + time + "\n"
                         + sensor.Name + ": " + reading.Value.ToString("F1")
                         + " " + reading.Unit + " (поріг " + sensor.Max + ")";
                    }
                }
                else if (state.Active)
                {
                    state.Active = false;
                    if (state.AlarmSent)
                    {
                        state.AlarmSent = false;
                        message = "НОРМА " + time + "\n"
                         + sensor.Name + ": " + reading.Value.ToString("F1")
                        + " " + reading.Unit + " (поріг " + sensor.Max + ")";
                    }
                }
            }
            if (message != null)
            {
                await _notifications.SendAsync(message);
            }
        }
        private SensorView? FindSensor(string topic)
        {
            foreach (SensorView sensor in _scheme.GetSensors())
            {
                if (sensor.Topic == topic)
                {
                    return sensor;
                }
            }
            return null;
        }
        private AlarmState GetState(string topic)
        {
            if (!_states.ContainsKey(topic))
            {
                _states[topic] = new AlarmState();
            }
            return _states[topic];
        }
        private class AlarmState
        {
            public bool Active { get; set; }
            public bool AlarmSent { get; set; }
            public DateTime LastAlarmSentUtc { get; set; } = DateTime.MinValue;
        }
    }

}
