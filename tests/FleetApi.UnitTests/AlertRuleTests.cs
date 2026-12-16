using FleetApi.Alerts;
using FleetApi.Domain;
using Microsoft.Extensions.Options;

namespace FleetApi.UnitTests;

public class AlertRuleTests
{
    private static readonly IOptions<AlertOptions> Options =
        Microsoft.Extensions.Options.Options.Create(new AlertOptions { SpeedLimitKph = 120, LowBatteryPercent = 20 });

    private static TelemetryReading Reading(double speed = 60, double battery = 80) =>
        new() { VehicleId = 1, SpeedKph = speed, BatteryPercent = battery };

    [Theory]
    [InlineData(0)]
    [InlineData(119.9)]
    [InlineData(120)] // exactly at the limit is allowed
    public void Overspeed_DoesNotFire_AtOrBelowLimit(double speed)
    {
        Assert.Null(new OverspeedRule(Options).Evaluate(Reading(speed: speed)));
    }

    [Fact]
    public void Overspeed_Fires_AboveLimit_WithReadableMessage()
    {
        var message = new OverspeedRule(Options).Evaluate(Reading(speed: 135.5));

        Assert.Equal("Speed 135.5 km/h exceeds limit of 120 km/h", message);
    }

    [Theory]
    [InlineData(20)] // exactly at the threshold is allowed
    [InlineData(100)]
    public void LowBattery_DoesNotFire_AtOrAboveThreshold(double battery)
    {
        Assert.Null(new LowBatteryRule(Options).Evaluate(Reading(battery: battery)));
    }

    [Fact]
    public void LowBattery_Fires_BelowThreshold()
    {
        Assert.Equal("Battery 5% is below 20%", new LowBatteryRule(Options).Evaluate(Reading(battery: 5)));
    }

    [Fact]
    public void Evaluator_ReturnsOneAlertPerFiringRule()
    {
        var evaluator = new AlertEvaluator([new OverspeedRule(Options), new LowBatteryRule(Options)], TimeProvider.System);

        var alerts = evaluator.Evaluate(Reading(speed: 150, battery: 10));

        Assert.Equal([AlertType.Overspeed, AlertType.LowBattery], alerts.Select(a => a.Type));
        Assert.All(alerts, a => Assert.Equal(1, a.VehicleId));
    }

    [Fact]
    public void Evaluator_ReturnsNoAlerts_ForNormalReading()
    {
        var evaluator = new AlertEvaluator([new OverspeedRule(Options), new LowBatteryRule(Options)], TimeProvider.System);

        Assert.Empty(evaluator.Evaluate(Reading()));
    }
}
