using System;
using BimContour.Revit.CurtainWallRounding.Core.Rounding;
using BimContour.Revit.CurtainWallRounding.Models;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.CurtainWallRounding;

/// <summary>
///     User settings of «Округление длины витража»: window size and column widths from
///     <see cref="UiSettings" />, plus the rounding direction, anchor and scope of the next run.
/// </summary>
public sealed class AppSettings : UiSettings
{
    public AppSettings()
    {
        // The results table with all columns fits the default window width without horizontal scroll.
        WindowWidth = 1240;
        WindowHeight = 720;
    }

    /// <summary>Whether the nearest, upper or lower multiple of five is the target; nearest by default.</summary>
    public RoundingDirection Direction { get; set; } = RoundingDirection.Nearest;

    /// <summary>Which part of the location line stays in place; the free end is chosen automatically by default.</summary>
    public AnchorMode Anchor { get; set; } = AnchorMode.Auto;

    /// <summary>Whether all curtain walls or only the selected ones are processed; the whole document by default.</summary>
    public RoundingScope Scope { get; set; } = RoundingScope.AllDocument;

    /// <summary>Replaces out-of-range values from an older or damaged settings file with defaults.</summary>
    /// <param name="settings">The loaded settings, or <see langword="null" />.</param>
    /// <returns>The normalized instance.</returns>
    public static AppSettings Normalize(AppSettings? settings)
    {
        settings ??= new AppSettings();
        if (!Enum.IsDefined(typeof(RoundingDirection), settings.Direction)) settings.Direction = RoundingDirection.Nearest;
        if (!Enum.IsDefined(typeof(AnchorMode), settings.Anchor)) settings.Anchor = AnchorMode.Auto;
        if (!Enum.IsDefined(typeof(RoundingScope), settings.Scope)) settings.Scope = RoundingScope.AllDocument;
        if (settings.WindowWidth <= 0) settings.WindowWidth = 1240;
        if (settings.WindowHeight <= 0) settings.WindowHeight = 720;
        return settings;
    }
}
