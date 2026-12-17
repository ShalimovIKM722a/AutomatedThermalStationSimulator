using AutomatedThermalStationSimulator;
using AutomatedThermalStationSimulator.Mqtt;
using Microsoft.Extensions.Configuration;
using Models;
using Models.Systems;
using MQTTnet;
using System.Globalization;
using System.Text.Json;

public class Program
{
    public static async Task Main()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddJsonFile(
                Path.Combine(AppContext.BaseDirectory, "appsettings.json"),
                optional: false,
                reloadOnChange: true)
            .Build();

        SensorConfiguration[] sensors = CreateSensors();

        ActuatorConfiguration[] actuators =
            CreateActuators(sensors, configuration);

        var factory = new MqttClientFactory();
        using var mqttClient = factory.CreateMqttClient();

        try
        {
            var options = new MqttClientOptionsBuilder()
                .WithTcpServer("127.0.0.1", 1883)
                .Build();

            await mqttClient.ConnectAsync(options);

            Console.WriteLine("Connected to MQTT broker.");

            mqttClient.ApplicationMessageReceivedAsync += e =>
            {
                string name = e.ApplicationMessage.Topic.Split('/')[^1];
                string command = e.ApplicationMessage.ConvertPayloadToString();

                var actuator = actuators.FirstOrDefault(
                    a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

                if (actuator is not null &&
                    Enum.TryParse(command, true, out ControlMode mode) &&
                    Enum.IsDefined(mode))
                {
                    actuator.Mode = mode;
                    Console.WriteLine($"Command: {actuator.Name} -> {mode}");
                }
                return Task.CompletedTask;
            };

            await mqttClient.SubscribeAsync(factory.CreateSubscribeOptionsBuilder()
                .WithTopicFilter("thermalStation/1/commands/#")
                .Build());

            await RunSimulationAsync(mqttClient, sensors, actuators);

            await mqttClient.DisconnectAsync();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error: {ex.Message}");
        }
    }

    private static SensorConfiguration[] CreateSensors()
    {
        var attorch = new AttorchCoulometer(
            "192.168.1.226",
            "yoOpb8-vX_b:xr~F"
        );

        _ = attorch.StartAsync(
            connectionTimeoutSeconds: 5,
            retryDelayMilliseconds: 3000,
            pollingIntervalMilliseconds: 1000);

        return
        [
            new(
                new BoilerTemperatureSensor("Boiler temperature"),
                "thermalStation/1/sensors/boiler/temperature",
                "°C"),

            new(
                new ThermalSensor("Outside temperature"),
                "thermalStation/1/sensors/outside/thermal",
                "°C"),

            new(
                new WaterLevelSensor("Water level"),
                "thermalStation/1/sensors/boiler/waterLevel",
                "cm"),

            new(
                new SteamSensor("Steam pressure"),
                "thermalStation/1/sensors/outside/steam",
                "bar"),

            new(
                new TurbineRotationSensor("Turbine rotation"),
                "thermalStation/1/sensors/turbine/rotation",
                "rpm"),

            new(
                new CurrentSensor("Input current", attorch),
                "thermalStation/1/sensors/inside/currentInput",
                "A"),

            new(
                new CurrentOutputSensor("Output current"),
                "thermalStation/1/sensors/inside/current",
                "A"),

            new(
                new VoltmeterSensor("Output voltage", attorch),
                "thermalStation/1/sensors/output/voltagOutput",
                "V"),

            new(
                new VoltageOutputSensor("Output voltage"),
                "thermalStation/1/sensors/outside/voltage",
                "V"),

            new(
                new SocSensor("Battery charge", attorch),
                "thermalStation/1/sensors/battery/soc",
                "%"),

            new(
                new OutputFlowMeterSensor("Water flow"),
                "thermalStation/1/sensors/boiler/outputFlow",
                "L/min")
        ];
    }

    private static ActuatorConfiguration[] CreateActuators(
        SensorConfiguration[] sensors,
        IConfiguration configuration)
    {
        Sensor boilerTemperature = sensors[0].Sensor;
        Sensor waterLevel = sensors[2].Sensor;

        double fuelOn = double.Parse(
            configuration["Actuators:FuelCombustion:OnLevel"]!,
            CultureInfo.InvariantCulture);

        double fuelOff = double.Parse(
            configuration["Actuators:FuelCombustion:OffLevel"]!,
            CultureInfo.InvariantCulture);

        double waterOn = double.Parse(
            configuration["Actuators:WaterFlowValve:OnLevel"]!,
            CultureInfo.InvariantCulture);

        double waterOff = double.Parse(
            configuration["Actuators:WaterFlowValve:OffLevel"]!,
            CultureInfo.InvariantCulture);

        return
        [
            new(
                "FuelCombustion",
                new FuelCombustion(),
                boilerTemperature,
                "thermalStation/1/actuators/fuelCombustion/state",
                onLevel: fuelOn,
                offLevel: fuelOff,
                onWhenAbove: false),

            new(
                "WaterFlowValve",
                new WaterFlowValve(),
                waterLevel,
                "thermalStation/1/actuators/waterFlowValve/state",
                onLevel: waterOn,
                offLevel: waterOff,
                onWhenAbove: false)
        ];
    }

    private static async Task RunSimulationAsync(
        IMqttClient mqttClient,
        SensorConfiguration[] sensors,
        ActuatorConfiguration[] actuators)
    {
        for (int iteration = 1; ; iteration++)
        {
            Console.WriteLine($"Iteration {iteration}.");

            foreach (var sensor in sensors)
            {
                await PublishSensorReadingAsync(mqttClient, sensor);
            }

            foreach (var actuator in actuators)
            {
                await UpdateActuatorAsync(mqttClient, actuator);
            }

            Console.WriteLine();

            await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }

    private static async Task PublishSensorReadingAsync(
     IMqttClient mqttClient,
     SensorConfiguration configuration)
    {
        configuration.Sensor.ReadValue();

        string payload = JsonSerializer.Serialize(new
        {
            value = Math.Round(configuration.Sensor.Value, 2),
            unit = configuration.Unit,
            measuredAtUtc = DateTimeOffset.UtcNow
        });

        var message = new MqttApplicationMessageBuilder()
            .WithTopic(configuration.Topic)
            .WithPayload(payload)
            .Build();

        await mqttClient.PublishAsync(message);

        Console.WriteLine(
            $"Published {configuration.Topic} -> {payload}");
    }

    private static async Task UpdateActuatorAsync(
        IMqttClient mqttClient,
        ActuatorConfiguration configuration)
    {
        string? reason = configuration.Evaluate();

        bool isOn = configuration.Actuator.IsOn;

        if (reason is null && configuration.PublishedState == isOn)
        {
            return;
        }

        string payload = JsonSerializer.Serialize(new
        {
            isOn = isOn,
            reason = reason ?? "initial state",
            changedAtUtc = DateTimeOffset.UtcNow
        });

        var message = new MqttApplicationMessageBuilder()
            .WithTopic(configuration.Topic)
            .WithPayload(payload)
            .WithRetainFlag()
            .Build();

        await mqttClient.PublishAsync(message);

        configuration.PublishedState = isOn;

        Console.WriteLine(
            $"Published {configuration.Topic} -> {payload}");
    }
}
