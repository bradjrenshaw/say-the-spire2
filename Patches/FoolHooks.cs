using System;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Runs;
using SayTheSpire2.Events;
using SayTheSpire2.Views;

namespace SayTheSpire2.Patches;

/// <summary>
/// Hooks for the Fool's combat panel (November beta; types resolved by name
/// and skipped on stable).
///
/// The game creates a melody symbol on the bow at the moment the local
/// player gains that melody, and only then — the panel belongs to your own
/// character. That creation is the announcement point.
///
/// Since the December beta a card can also lose every melody mid-turn (Steady
/// Cadence, through MelodyCmd.LoseAll). The hook runs before the loss, while
/// the melodies held can still be read; the turn ending doesn't go through it.
/// </summary>
public static class FoolHooks
{
    public static void Initialize(Harmony harmony)
    {
        if (AccessTools.TypeByName("MegaCrit.Sts2.Core.Nodes.Combat.NFoolCombatSymbol") is { } symbolType)
            HarmonyHelper.PatchIfFound(harmony, symbolType, "Create",
                typeof(FoolHooks), nameof(MelodySymbolCreatedPostfix), "FoolCombatSymbol Create");
        if (AccessTools.TypeByName("MegaCrit.Sts2.Core.Commands.MelodyCmd") is { } melodyType)
            HarmonyHelper.PatchIfFound(harmony, melodyType, "LoseAll",
                typeof(FoolHooks), nameof(MelodiesLosingPrefix), "MelodyCmd LoseAll", isPrefix: true);
    }

    public static void MelodiesLosingPrefix(Player player)
    {
        try
        {
            // Null for other players: the game shows you only your own melodies.
            if (MelodiesView.FromCombatState(player.PlayerCombatState) is not { } melodies) return;
            var held = melodies.ActiveTitles;
            if (held.Count > 0)
                EventDispatcher.Enqueue(new MelodyEvent(player.Creature, string.Join(", ", held), lost: true));
        }
        catch (Exception e)
        {
            Log.Error($"[AccessibilityMod] Melodies lost hook error: {e.Message}");
        }
    }

    // __0 is the melody's CardTag, boxed: the Wah/Cho/Ki members are beta-only.
    public static void MelodySymbolCreatedPostfix(object __0)
    {
        try
        {
            var me = LocalContext.GetMe(RunManager.Instance.DebugOnlyGetState());
            if (me?.Creature == null) return;
            EventDispatcher.Enqueue(new MelodyEvent(me.Creature, MelodiesView.TitleOf(__0)));
        }
        catch (Exception e)
        {
            Log.Error($"[AccessibilityMod] Melody gained hook error: {e.Message}");
        }
    }
}
