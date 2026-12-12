namespace UpsTools.Core;

/// <summary>Vendor-neutral snapshot of a UPS. Values are null when the device doesn't report them.</summary>
public sealed record UpsStatus
{
    public required DateTimeOffset Timestamp { get; init; }

    public string? Model { get; init; }
    public string? Serial { get; init; }

    /// <summary>True while mains power is present at the UPS input.</summary>
    public bool? GridPresent { get; init; }

    public int? BatteryPercent { get; init; }
    public double? CapacityWh { get; init; }

    public double? AcInputVoltage { get; init; }
    public double? AcOutputVoltage { get; init; }

    public double? AcInputW { get; init; }
    public double? DcInputW { get; init; }
    public double? AcOutputW { get; init; }
    public double? DcOutputW { get; init; }

    /// <summary>
    /// <see cref="TotalOutputW"/> averaged over the last few minutes (<see cref="LoadAverage"/>); null on a reading that
    /// hasn't been through one.
    /// </summary>
    public double? AverageOutputW { get; init; }

    public double? TotalInputW => Sum(AcInputW, DcInputW);
    public double? TotalOutputW => Sum(AcOutputW, DcOutputW);

    /// <summary>
    /// Approximate power into (+) or out of (−) the battery: total input minus total output.
    /// Conversion losses are ignored, so small values near zero mean "idle".
    /// </summary>
    public double? BatteryFlowW => TotalInputW is { } input && TotalOutputW is { } output ? input - output : null;

    /// <summary>How long the UPS itself says its battery would last; null when it doesn't say.</summary>
    public TimeSpan? ReportedRuntime { get; init; }

    /// <summary>How long the UPS itself says charging to full will take; null when it doesn't say.</summary>
    public TimeSpan? ReportedChargeTime { get; init; }

    /// <summary>Above this much power into the battery it counts as charging; below, idle (conversion losses).</summary>
    public const double ChargingThresholdW = 5;

    /// <summary>The battery is charging and not full yet (<see cref="ChargingThresholdW"/>).</summary>
    public bool IsCharging => BatteryFlowW > ChargingThresholdW && BatteryPercent is < 100;

    /// <summary>The load <see cref="EstimatedRuntime"/> is worked out for: the average one when known, else the current one.</summary>
    public double? RuntimeLoadW => AverageOutputW ?? TotalOutputW;

    /// <summary>
    /// How long the battery would last by its stored energy: remaining energy divided by <see cref="RuntimeLoadW"/>,
    /// when the capacity and a real load are known.
    /// </summary>
    public TimeSpan? CalculatedRuntime =>
        BatteryPercent is { } soc && CapacityWh is { } capacity && RuntimeLoadW is { } load && load >= 1
            ? TimeSpan.FromHours(capacity * soc / 100.0 / load)
            : null;

    /// <summary>
    /// How long the battery would last: the shorter of <see cref="CalculatedRuntime"/> and the UPS's own
    /// <see cref="ReportedRuntime"/>, as either can be too long (the Elite 100 V2's own runs far longer than its
    /// battery can).
    /// </summary>
    public TimeSpan? EstimatedRuntime => (CalculatedRuntime, ReportedRuntime) switch
    {
        ({ } calculated, { } reported) => calculated < reported ? calculated : reported,
        var (calculated, reported) => calculated ?? reported,
    };

    /// <summary>
    /// While <see cref="IsCharging"/>: how long until the battery is full. The UPS's own estimate when it has one,
    /// as it knows how charging slows down near full; otherwise the energy still to store divided by the power into
    /// the battery.
    /// </summary>
    public TimeSpan? EstimatedChargeTime =>
        !IsCharging ? null
        : ReportedChargeTime is { } reported ? reported
        : BatteryPercent is { } soc && CapacityWh is { } capacity && BatteryFlowW is { } flow
            ? TimeSpan.FromHours(capacity * (100 - soc) / 100.0 / flow)
            : null;

    private static double? Sum(double? a, double? b) => a is null && b is null ? null : (a ?? 0) + (b ?? 0);
}
