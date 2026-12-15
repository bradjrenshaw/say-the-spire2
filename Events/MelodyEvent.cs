using MegaCrit.Sts2.Core.Entities.Creatures;
using SayTheSpire2.Localization;
using SayTheSpire2.Multiplayer;
using SayTheSpire2.Settings;

namespace SayTheSpire2.Events;

/// <summary>
/// The local player gained a melody (the Fool's Wah / Cho / Ki), or lost the
/// ones they held to a card: the game adds or removes the symbols on the bow.
/// Reads like a power change, "The Fool gained Wah Melody" / "The Fool lost
/// Wah Melody, Ki Melody". Melodies all drop at the end of the turn, which
/// isn't announced.
/// </summary>
[EventSettings("melody", "Melodies", category: "Combat", hasSourceFilter: true, allowOtherPlayers: false, allowEnemies: false)]
public class MelodyEvent : GameEvent
{
    private readonly string _creatureName;
    private readonly string _melodies;
    private readonly bool _lost;

    public MelodyEvent(Creature creature, string melodies, bool lost = false)
    {
        Source = creature;
        _creatureName = MultiplayerHelper.GetCreatureName(creature);
        _melodies = melodies;
        _lost = lost;
    }

    public override Message? GetMessage() =>
        Message.Localized("ui", _lost ? "EVENT.POWER_LOST" : "EVENT.POWER_GAINED_NO_AMOUNT",
            new { creature = _creatureName, power = _melodies });
}
