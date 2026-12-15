using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes.Screens.RunHistoryScreen;

namespace SayTheSpire2.Views;

/// <summary>
/// View over a Dread run's player icon in run history. Since the December
/// beta the number on it is that run's win streak rather than the ascension
/// level: counting the run itself if it was won, the streak it ended if it
/// was lost, "?" when the game doesn't know it (other players, older runs)
/// and nothing at zero or for custom runs. A lost run also gets its own icon.
///
/// <see cref="FromIcon"/> returns null for runs in other modes and on
/// branches where the number is still the ascension level.
/// </summary>
public sealed class DreadHistoryView
{
    // December beta; null on branches without the streak on the icon.
    private static readonly FieldInfo? WonField =
        AccessTools.Field(typeof(NRunHistoryPlayerIcon), "_won");

    // Resolved only where the streak exists; a rename there should crash.
    private static readonly FieldInfo? IsCustomField =
        WonField == null ? null : AccessTools.Field(typeof(NRunHistoryPlayerIcon), "_isCustom")!;
    private static readonly FieldInfo? GameModeField =
        WonField == null ? null : AccessTools.Field(typeof(NRunHistoryPlayerIcon), "_gameMode")!;
    private static readonly FieldInfo AscensionLabelField =
        AccessTools.Field(typeof(NRunHistoryPlayerIcon), "_ascensionLabel")!;

    private readonly NRunHistoryPlayerIcon _icon;

    private DreadHistoryView(NRunHistoryPlayerIcon icon) { _icon = icon; }

    public static DreadHistoryView? FromIcon(NRunHistoryPlayerIcon icon) =>
        GameModeField?.GetValue(icon)?.ToString() == "Dread" ? new DreadHistoryView(icon) : null;

    /// <summary>The run shows the lost-run icon (custom runs never do).</summary>
    public bool ShowsLoss =>
        WonField?.GetValue(_icon) is false && IsCustomField?.GetValue(_icon) is false;

    /// <summary>The streak on the icon, or null when it shows none or "?".</summary>
    public int? Streak =>
        AscensionLabelField.GetValue(_icon) is Label label
        && int.TryParse(label.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var streak)
            ? streak
            : null;

    /// <summary>
    /// What the icon shows, in the game's own words: "Dread", "Defeat" for a
    /// lost run, "Streak 3".
    /// </summary>
    public IReadOnlyList<string> Lines
    {
        get
        {
            var lines = new List<string> { DreadRunView.ModeTitleText };
            if (ShowsLoss)
                lines.Add(new LocString("game_over_screen", "BANNER.lose2").GetFormattedText());
            if (Streak is { } streak)
                lines.Add(DreadRunView.FormatStreak(streak));
            return lines;
        }
    }
}
