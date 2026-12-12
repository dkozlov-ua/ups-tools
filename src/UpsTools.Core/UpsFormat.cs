using System.Globalization;

namespace UpsTools.Core;

/// <summary>Short display formats shared by the dashboard and notifications.</summary>
public static class UpsFormat
{
    public static string Watts(double? w) => w is { } v ? $"{v.ToString("0", CultureInfo.CurrentCulture)} W" : "—";

    /// <summary>Estimates longer than this are no use (a near-idle load, a UPS's "don't know"): shown as a dash.</summary>
    public static readonly TimeSpan MaxEstimate = TimeSpan.FromHours(99);

    /// <summary>An estimated time left or to full: <see cref="Duration"/>, or a dash when unknown or over <see cref="MaxEstimate"/>.</summary>
    public static string Estimate(TimeSpan? t) => IsShown(t) ? Duration(t!.Value) : "—";

    /// <summary>Whether <see cref="Estimate"/> shows a time rather than a dash.</summary>
    public static bool IsShown(TimeSpan? t) => t is { } v && v <= MaxEstimate;

    public static string Duration(TimeSpan t) => t.TotalHours >= 1
        ? $"{(int)t.TotalHours} h {t.Minutes:00} m"
        : $"{Math.Max(0, (int)t.TotalMinutes)} m";
}
