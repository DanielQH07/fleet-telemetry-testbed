using FleetApi.Domain;
using Microsoft.Extensions.Options;

namespace FleetApi.Alerts;

public sealed class AlertOptions
{
    public const string SectionName = "Alerts";

    public double SpeedLimitKph { get; set; } = 120;
    public double LowBatteryPercent { get; set; } = 20;
}

/// <summary>A single condition checked against every incoming telemetry reading.</summary>
public interface IAlertRule
{
    AlertType Type { get; }

    /// <returns>An alert message when the rule fires, otherwise <c>null</c>.</returns>
    string? Evaluate(TelemetryReading reading);
}

public sealed class OverspeedRule(IOptions<AlertOptions> options) : IAlertRule
{
    private readonly double _limit = options.Value.SpeedLimitKph;

    public AlertType Type => AlertType.Overspeed;

    public string? Evaluate(TelemetryReading reading) =>
        reading.SpeedKph > _limit
            ? FormattableString.Invariant($"Speed {reading.SpeedKph:0.#} km/h exceeds limit of {_limit:0.#} km/h")
            : null;
}

public sealed class LowBatteryRule(IOptions<AlertOptions> options) : IAlertRule
{
    private readonly double _threshold = options.Value.LowBatteryPercent;

    public AlertType Type => AlertType.LowBattery;

    public string? Evaluate(TelemetryReading reading) =>
        reading.BatteryPercent < _threshold
            ? FormattableString.Invariant($"Battery {reading.BatteryPercent:0.#}% is below {_threshold:0.#}%")
            : null;
}

/// <summary>Runs every registered rule and turns the ones that fire into alerts.</summary>
public sealed class AlertEvaluator(IEnumerable<IAlertRule> rules, TimeProvider clock)
{
    private readonly IReadOnlyList<IAlertRule> _rules = rules.ToList();

    public IReadOnlyList<Alert> Evaluate(TelemetryReading reading)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var alerts = new List<Alert>();

        foreach (var rule in _rules)
        {
            var message = rule.Evaluate(reading);
            if (message is null)
            {
                continue;
            }

            alerts.Add(new Alert
            {
                VehicleId = reading.VehicleId,
                Reading = reading,
                Type = rule.Type,
                Message = message,
                CreatedAtUtc = now,
            });
        }

        return alerts;
    }
}
