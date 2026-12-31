using System;
using System.Collections.Generic;
using System.Linq;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadDungeonRules()
    {
        ObjectConstants("dungeon_shared", ("entry-min-y", 120), ("entry-radius", 8), ("eye-statue-tile", 0xee),
            ("eye-initial-y-offset", -2), ("portal-position", 0x57), ("portal-radius", 3), ("portal-spin-updates", 48),
            ("portal-sound", 0x8d), ("portal-source-transition", 2), ("portal-destination-transition", 0),
            ("portal-destination-parameter", 0));
        if (!_ages) return;
        ObjectConstants("spirits_grave", ("moving-platform-spawn-wait", 30), ("torch-count", 2),
            ("torch-tile", 0x45), ("solve-sound", 0x77), ("light-torch-sound", 0x72));
        int body = _symbols["pumpkinHead_body_state08"], ghost = _symbols["pumpkinHead_ghost_state08"];
        ObjectConstants("dungeon_boss", ("pumpkin-body-palette", _rom[body + 13] & 7),
            ("pumpkin-ghost-palette", _rom[ghost + 10] & 7));

        int cube = _symbols["interactionCode19@state0"];
        if (_rom[cube + 10] != 0x3e || _rom[cube + 12] != 0xcd ||
            Word(cube + 13) != _symbols["objectSetCollideRadius"])
            throw new System.IO.InvalidDataException("Colored cube state zero must call objectSetCollideRadius with an immediate.");
        var movement = new List<(string, int)>
        {
            ("treasure-puff-wait", _rom[_symbols["interactionCode60@spawnMode1"] + 12]), ("platform-speed", 20),
            ("platform-wait", 8), ("cube-push-frames", 20), ("cube-hole-frames", 10), ("cube-collision-radius", _rom[cube + 11]), ("move-block-sound", 0x7f)
        };
        int radii = _symbols["interactionCode79@collisionRadii"];
        for (int i = 0; i < 6; i++)
        {
            movement.Add(($"platform-radius-{i}-y", _rom[radii++]));
            movement.Add(($"platform-radius-{i}-x", _rom[radii++]));
        }
        ObjectConstants("dungeon_object_behavior", movement.ToArray());

        int platform = _symbols["interactionCodea4@state0"];
        var interactions = new List<(string, int)>
        {
            ("standard-floor", 0xa0), ("red-floor", 0x9d), ("yellow-floor", 0x9e), ("blue-floor", 0x9f),
            ("red-toggle-floor", 0xad), ("yellow-toggle-floor", 0xae), ("blue-toggle-floor", 0xaf),
            ("red-pushable-block", 0x2c), ("yellow-pushable-block", 0x2d), ("blue-pushable-block", 0x2e),
            ("somaria-block", 0xda), ("chest", 0xf1), ("toggle-center-min", 4), ("toggle-center-max", 12),
            ("enemy-chest-wait", 30), ("falling-key-spawn-delay", 40),
            ("falling-key-grab-mode", _rom[_symbols["treasureObjectData30"] + 4] & 7),
            ("track-tl", 0x59), ("track-br", 0x5a), ("track-bl", 0x5b), ("track-tr", 0x5c),
            ("track-horizontal", 0x5d), ("track-vertical", 0x5e), ("minecart-platform", 0x5f),
            ("minecart-door-up", 0x7c), ("minecart-speed", 0x28), ("minecart-mount-push", 4),
            ("circular-speed", _rom[platform + 16]), ("circular-collision-radius", _rom[platform + 10]),
            ("circular-initial-counter", _rom[platform + 20]), ("circular-center-y", _rom[platform + 34]),
            ("circular-center-x", _rom[platform + 33]), ("circular-radius", _rom[platform + 36]),
            ("circular-turn-frames", _rom[_symbols["interactionCodea4@state1"] + 6]),
            ("circular-tangent-offset", _rom[platform + 44])
        };
        for (int i = 0; i < 3; i++)
            interactions.Add(($"circular-angle-{i}", _rom[_symbols["interactionCodea4@angles"] + i]));
        int replacements = _symbols["interactionCode78@tileReplacement"];
        for (int i = 0; i < 24; i++)
        {
            interactions.Add(($"switch-{i}-off", _rom[replacements++]));
            interactions.Add(($"switch-{i}-on", _rom[replacements++]));
        }
        ObjectConstants("dungeon_interaction", interactions.ToArray());

        int ridge = _symbols["interactiondc_subid0D"], tomb = _symbols["interactiondc_subid0E@state1"];
        int seed = _symbols["partCode33@subid0_state0"], child = _symbols["func_65d5"];
        int armos = _symbols["moonlitGrotto_onArmosSwitchPressed"];
        int orb = _symbols["moonlitGrotto_orb"];
        if (_rom[orb] != 0xf8 || _rom[orb + 1] != 0x03 || _rom[orb + 4] != 0xff)
            throw new System.IO.InvalidDataException("Moonlit orb must be a single source obj_Part record.");
        ObjectConstants("dungeon_mechanic",
            ("ridge-bridge-angle-0c", _rom[ridge + 16]), ("ridge-bridge-angle-0d", _rom[ridge + 23]),
            ("ancient-tomb-grave-tile", _rom[tomb + 4]), ("ancient-tomb-solve-wait", _rom[tomb + 21]),
            ("overworld-switch-on", 0x9e), ("bridge-step-wait", 10), ("bridge-first-tile", 0x6a),
            ("bridge-tile-count", 6), ("switch-off-tile", 10), ("switch-on-tile", 11), ("switch-radius-y", 4),
            ("switch-radius-x", 4), ("switch-collision-z", -6), ("switch-hit-lockout", 28), ("switch-sound", 0x7e),
            ("chest-tile", 0xf1), ("chest-wait", 15), ("puff-sound", 0x98), ("moonlit-global-flag", 0x0f),
            ("moonlit-all-crystals-mask", 0xf0), ("moonlit-room-flag", 0x40),
            ("moonlit-crystal-background-tile", Operand("partCode24@normalStatus", 30)),
            ("moonlit-crystal-collision", Operand("objectMakeTileSolid", 4)),
            ("moonlit-crystal-radius-y", 4), ("moonlit-crystal-radius-x", 4), ("moonlit-orb-position", _rom[orb + 3]),
            ("moonlit-orb-subid", _rom[orb + 2]), ("moonlit-orb-mask", 1 << (_rom[orb + 2] & 7)), ("seed-bouncer-background-tile", _rom[seed + 41]),
            ("seed-bouncer-tile-collision", _rom[_symbols["objectMakeTileSolid"] + 4]),
            ("seed-bouncer-child-y", _rom[child + 7]), ("seed-bouncer-child-x", _rom[child + 6]),
            ("seed-bouncer-child-z", (sbyte)_rom[child + 18]), ("seed-bouncer-period", _rom[seed + 16]),
            ("moonlit-armos-chest-position", 0x69), ("moonlit-button-key-y", _rom[armos + 3]),
            ("moonlit-button-key-x", _rom[armos + 4]), ("moonlit-armos-source-tile", _rom[armos + 9]),
            ("moonlit-armos-replacement-tile", _rom[armos + 10]), ("moonlit-key-goal-position", 0x4a),
            ("moonlit-key-goal-tile", 0x2a), ("moonlit-first-wait", 30), ("moonlit-rumble-wait", 180),
            ("moonlit-all-wait", 30), ("moonlit-explosion-wait", 90), ("moonlit-solve-wait", 30),
            ("moonlit-rumble-sound", 0xb8), ("moonlit-big-explosion-sound", 0x79), ("moonlit-solve-sound", 0x4d),
            ("moonlit-break-sound", 0x73), ("moonlit-break-sound-delay", 2));
    }
}
