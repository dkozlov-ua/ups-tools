using System.Globalization;
using UpsTools.Core;
using UpsTools.Core.Bluetti;

namespace UpsTools.Tests;

[Collection("Environment")]
public class UpsModelTests
{
    private static UpsStatus Status => new() { Timestamp = DateTimeOffset.UnixEpoch };

    [Fact]
    public void Totals_are_null_only_when_both_parts_are_unknown()
    {
        Assert.Null(Status.TotalInputW);
        Assert.Null(Status.TotalOutputW);
        Assert.Equal(5, (Status with { AcInputW = 5 }).TotalInputW);
        Assert.Equal(7, (Status with { DcInputW = 7 }).TotalInputW);
        Assert.Equal(12, (Status with { AcOutputW = 10, DcOutputW = 2 }).TotalOutputW);
    }

    [Fact]
    public void Battery_flow_is_input_minus_output_when_both_are_known()
    {
        Assert.Null((Status with { AcInputW = 100 }).BatteryFlowW);
        Assert.Null((Status with { AcOutputW = 100 }).BatteryFlowW);
        Assert.Equal(50, (Status with { AcInputW = 150, AcOutputW = 100 }).BatteryFlowW);
        Assert.Equal(-120, (Status with { AcInputW = 0, AcOutputW = 100, DcOutputW = 20 }).BatteryFlowW);
    }

    [Fact]
    public void Runtime_uses_the_average_load_when_there_is_one()
    {
        var status = Status with { BatteryPercent = 50, CapacityWh = 1000, AcOutputW = 250, AverageOutputW = 100 };
        Assert.Equal(100, status.RuntimeLoadW);
        Assert.Equal(TimeSpan.FromHours(5), status.EstimatedRuntime);
        Assert.Null((status with { AverageOutputW = 0.5 }).EstimatedRuntime); // no real load on average
    }

    [Fact]
    public void Runtime_is_estimated_from_stored_energy_and_load()
    {
        var status = Status with { BatteryPercent = 50, CapacityWh = 1000, AcOutputW = 100, DcOutputW = 25 };
        Assert.Equal(TimeSpan.FromHours(4), status.EstimatedRuntime);
    }

    [Theory]
    [InlineData(null, 1000.0, 100.0)]
    [InlineData(50, null, 100.0)]
    [InlineData(50, 1000.0, null)]
    [InlineData(50, 1000.0, 0.5)] // no real load: it would last "forever"
    public void Runtime_is_unknown_without_enough_data(int? soc, double? capacity, double? load)
    {
        var status = Status with { BatteryPercent = soc, CapacityWh = capacity, AcOutputW = load };
        Assert.Null(status.EstimatedRuntime);
    }

    [Theory]
    [InlineData(null, 5.0)]       // the UPS doesn't say: the calculated one
    [InlineData(3.0, 3.0)]        // the UPS says less: its own
    [InlineData(400.0, 5.0)]      // the UPS says far more (as the Elite 100 V2 does): the calculated one
    public void Runtime_is_the_shorter_of_the_calculated_and_the_reported_one(double? reportedHours, double expectedHours)
    {
        var status = Status with
        {
            BatteryPercent = 50, CapacityWh = 1000, AcOutputW = 100,
            ReportedRuntime = reportedHours is { } h ? TimeSpan.FromHours(h) : null,
        };
        Assert.Equal(TimeSpan.FromHours(expectedHours), status.EstimatedRuntime);
    }

    [Fact]
    public void Runtime_is_the_reported_one_when_it_cant_be_calculated()
    {
        // No capacity known (an untested Bluetti model): the UPS's own estimate.
        var status = Status with { BatteryPercent = 50, AcOutputW = 100, ReportedRuntime = TimeSpan.FromMinutes(42) };
        Assert.Equal(TimeSpan.FromMinutes(42), status.EstimatedRuntime);
    }

    [Fact]
    public void Charge_time_is_the_energy_still_to_store_over_the_power_into_the_battery()
    {
        var status = Status with { BatteryPercent = 60, CapacityWh = 1000, AcInputW = 300, AcOutputW = 100 };
        Assert.True(status.IsCharging);
        Assert.Equal(TimeSpan.FromHours(2), status.EstimatedChargeTime); // 400 Wh at 200 W
    }

    [Fact]
    public void Charge_time_is_the_upss_own_when_it_reports_one()
    {
        var status = Status with
        {
            BatteryPercent = 60, CapacityWh = 1000, AcInputW = 300, AcOutputW = 100, ReportedChargeTime = TimeSpan.FromMinutes(150),
        };
        Assert.Equal(TimeSpan.FromMinutes(150), status.EstimatedChargeTime);
    }

    [Theory]
    [InlineData(60, 0.0, 100.0)] // discharging
    [InlineData(60, 103.0, 100.0)] // idle: conversion losses only
    [InlineData(100, 300.0, 100.0)] // full
    public void There_is_no_charge_time_unless_charging(int soc, double input, double output)
    {
        var status = Status with
        {
            BatteryPercent = soc, CapacityWh = 1000, AcInputW = input, AcOutputW = output,
            ReportedChargeTime = TimeSpan.FromMinutes(30),
        };
        Assert.False(status.IsCharging);
        Assert.Null(status.EstimatedChargeTime);
    }

    [Fact]
    public void Estimates_too_long_to_mean_anything_show_as_a_dash()
    {
        Assert.Equal("—", UpsFormat.Estimate(null));
        Assert.Equal("20 h 00 m", UpsFormat.Estimate(UpsFormat.MaxEstimate));
        Assert.Equal("—", UpsFormat.Estimate(UpsFormat.MaxEstimate + TimeSpan.FromMinutes(1)));
        Assert.Equal("—", UpsFormat.Estimate(TimeSpan.FromHours(500)));
        Assert.Equal("1 h 30 m", UpsFormat.Estimate(TimeSpan.FromMinutes(90)));
    }

    [Fact]
    public void Formats_watts_and_durations()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Assert.Equal("—", UpsFormat.Watts(null));
        Assert.Equal("157 W", UpsFormat.Watts(156.6));
        Assert.Equal("0 W", UpsFormat.Watts(0));
        Assert.Equal("0 m", UpsFormat.Duration(TimeSpan.FromSeconds(59)));
        Assert.Equal("0 m", UpsFormat.Duration(TimeSpan.FromMinutes(-5)));
        Assert.Equal("59 m", UpsFormat.Duration(TimeSpan.FromMinutes(59.9)));
        Assert.Equal("1 h 00 m", UpsFormat.Duration(TimeSpan.FromHours(1)));
        Assert.Equal("26 h 05 m", UpsFormat.Duration(TimeSpan.FromMinutes(26 * 60 + 5)));
    }

    [Theory]
    [InlineData(UpsEventKind.GridLost, "Grid lost", new[] { UpsEventKind.GridRestored })]
    [InlineData(UpsEventKind.BatteryLow, "Battery low", new UpsEventKind[0])]
    [InlineData(UpsEventKind.GridRestored, "Grid restored", new[] { UpsEventKind.GridLost, UpsEventKind.BatteryLow })]
    [InlineData(UpsEventKind.UpsUnreachable, "UPS unreachable", new[] { UpsEventKind.UpsReachable })]
    [InlineData(UpsEventKind.UpsReachable, "UPS reachable again", new[] { UpsEventKind.UpsUnreachable })]
    public void Event_kinds_have_a_title_the_events_they_stop_and_a_description(UpsEventKind kind, string title, UpsEventKind[] stops)
    {
        Assert.Equal(title, kind.Title());
        Assert.Equal(stops, kind.Stops());
        Assert.EndsWith(".", kind.Description());
    }

    [Fact]
    public void Grid_restored_stops_everything_queued_for_the_outage()
    {
        // Whatever stops one event's scripts is the event that undoes it.
        foreach (var kind in Enum.GetValues<UpsEventKind>())
            foreach (var stopped in kind.Stops())
                Assert.NotEqual(kind, stopped);
        Assert.Contains(UpsEventKind.BatteryLow, UpsEventKind.GridRestored.Stops());
        Assert.DoesNotContain(UpsEventKind.BatteryLow, UpsEventKind.GridLost.Stops());
    }

    [Fact]
    public void Unreachable_description_names_the_failure_count()
    {
        Assert.Contains($"{UpsStateTracker.DefaultFailuresBeforeUnreachable} polls in a row", UpsEventKind.UpsUnreachable.Description());
    }

    [Fact]
    public void Unknown_event_kinds_fall_back_to_their_name()
    {
        var unknown = (UpsEventKind)99;
        Assert.Equal("99", unknown.Title());
        Assert.Empty(unknown.Stops());
        Assert.Equal("", unknown.Description());
    }

    [Fact]
    public void The_registry_has_the_bluetti_and_ecoflow_drivers_unless_the_simulator_is_on()
    {
        var drivers = new UpsDrivers();
        Assert.Equal(["bluetti-ble", "ecoflow-ble"], drivers.All.Select(d => d.Id));
        Assert.Equal(["Bluetti (Bluetooth LE)", "EcoFlow (Bluetooth LE)"], drivers.All.Select(d => d.DisplayName));
        Assert.Equal([false, true], drivers.All.Select(d => d.RequiresUserId));
        Assert.Same(drivers.All[1], drivers.Find("ecoflow-ble"));
        Assert.Null(drivers.Find("nope"));
    }

    [Fact]
    public void Titles_name_the_brand()
    {
        Assert.Equal("Bluetti EL100V2", new PairedUps("bluetti-ble", "A", "N", "EL100V2").Title);
        Assert.Equal("EcoFlow River 3 Plus", new DiscoveredUps("ecoflow-ble", "A", "R631X", "River 3 Plus", -50).Title);
        Assert.Equal("Bluetti Simulator", new PairedUps("simulated", "A", "N", "Simulator").Title);
    }

    [Fact]
    public void The_user_id_is_saved_only_when_there_is_one()
    {
        var bluetti = System.Text.Json.JsonSerializer.Serialize(new PairedUps("bluetti-ble", "A", "N", "EL100V2"));
        Assert.DoesNotContain("UserId", bluetti);
        Assert.DoesNotContain("Title", bluetti);

        var ecoflow = new PairedUps("ecoflow-ble", "A", "R631X", "River 3 Plus", "123");
        var json = System.Text.Json.JsonSerializer.Serialize(ecoflow);
        Assert.Contains("\"UserId\":\"123\"", json);
        Assert.Equal(ecoflow, System.Text.Json.JsonSerializer.Deserialize<PairedUps>(json));
        Assert.Null(System.Text.Json.JsonSerializer.Deserialize<PairedUps>(bluetti)!.UserId);
    }

    [Fact]
    public void The_bluetti_driver_refuses_unknown_models()
    {
        var driver = new BluettiBleDriver();
        var error = Assert.Throws<NotSupportedException>(() =>
            driver.CreateConnection(new PairedUps("bluetti-ble", "00:11:22:33:44:55", "X", "AC500")));
        Assert.Equal("Bluetti model 'AC500' is not supported", error.Message);
    }

    [Fact]
    public async Task The_bluetti_driver_connects_lazily()
    {
        var driver = new BluettiBleDriver();
        // Creating it touches no Bluetooth: the address only has to parse.
        await using var connection = driver.CreateConnection(new PairedUps("bluetti-ble", "00:11:22:33:44:55", "X", "el100v2"));
        Assert.IsType<BluettiConnection>(connection);
    }
}
