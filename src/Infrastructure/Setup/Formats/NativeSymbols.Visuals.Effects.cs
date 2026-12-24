using System;
using System.IO;
using System.Linq;
using System.Buffers.Binary;

namespace Oracles.Importer;

internal readonly partial record struct VisualActor
{
    internal static VisualActor Effect(string path, string key, string variant) => path switch
    {
        "objects/octoroks.tsv" or "objects/crows.tsv" or "objects/stalfos.tsv" => new(VisualDomain.Enemy, Convert.ToByte(key, 16), Convert.ToByte(variant, 16)),
        "objects/placed_parts.tsv" => new(VisualDomain.Part, Convert.ToByte(key, 16), 0),
        "objects/business_scrub.tsv" => new(VisualDomain.Interaction, 0xce, 0),
        "metadata/facade.tsv" => new(VisualDomain.Part, 0x2e, 0),
        "effects/grass_debris.tsv" or "effects/rock_debris.tsv" => new(VisualDomain.Interaction, Convert.ToByte(key, 16), 0),
        "effects/shovel_debris.tsv" => new(VisualDomain.Interaction, 0x0a, 0),
        "effects/fall_down_hole.tsv" => new(VisualDomain.Interaction, 0x0f, 0),
        "effects/side_scroll_bubble.tsv" => new(VisualDomain.Interaction, 0x91, 0),
        "effects/music_note.tsv" => new(VisualDomain.Interaction, 0xa0, 1),
        "effects/snore.tsv" => new(VisualDomain.Interaction, 0xa0, 0),
        "effects/era_info.tsv" => new(VisualDomain.Interaction, 0xe0, Convert.ToByte(key, 16)),
        "effects/enemy_death_puff.tsv" => new(VisualDomain.Part, 0x02, 0),
        "effects/boss_shadow.tsv" => new(VisualDomain.Part, 0x07, 0),
        "effects/volcano_rock.tsv" => new(VisualDomain.Part, 0x11, 1),
        "effects/burning_enemy.tsv" => new(VisualDomain.Part, 0x12, 0),
        "effects/octorok_projectile.tsv" => new(VisualDomain.Part, 0x18, 0),
        "effects/zora_fire.tsv" => new(VisualDomain.Part, 0x19, 0),
        "effects/enemy_arrow.tsv" => new(VisualDomain.Part, 0x1a, 0),
        "effects/stalfos_bone.tsv" => new(VisualDomain.Part, 0x1c, 0),
        "effects/keese_fire.tsv" => new(VisualDomain.Part, 0x20, 0),
        "effects/falling_boulder.tsv" => new(VisualDomain.Part, 0x45, 0),
        "effects/smog_projectile.tsv" => new(VisualDomain.Part, 0x4a, 0),
        "effects/black_tower_flame.tsv" => new(VisualDomain.Part, 0x59, 0),
        "effects/moblin_cannon.tsv" when key.StartsWith("part", StringComparison.Ordinal) => new(VisualDomain.Part, Convert.ToByte(key[4..], 16), 0),
        "effects/moblin_cannon.tsv" => new(VisualDomain.Interaction, 0x56, 0),
        _ => default
    };

    internal string EffectValue(string field, VisualProperties properties, byte[] rom, NativeSymbols bindings, bool ages)
    {
        int Read(string name, int displacement) => rom[bindings[name] + displacement];
        const string debris = "interactionCode0c", bubble = "interactionCode91@subid00", note = "interactionCodea0";
        const string era = "interactionCodee0", damage = "applyDamageToLink@damageTypeTable";

        if (field == "attacks") return string.Join(',', rom.AsSpan(bindings["facade_attack_table"], 4).ToArray());
        if (field == "mode") return (rom[properties.Address + 1] & 127).ToString("x2");
        int value = field switch
        {
            "palette-b" => properties.Palette + 1,
            "initial-collision" => rom[properties.Address + 1] >> 7,
            "counter-mask" => Read("octorok_state_uninitialized@counter1Ranges", SubId),
            "speed-raw" when Domain == VisualDomain.Enemy => Id switch
            {
                0x09 => Read("octorok_state_uninitialized", (SubId & 1) == 0 ? 17 : 21),
                0x31 => Read("stalfos_state_uninitialized", 1),
                0x41 or 0x4c => Read("crow_speeds", SubId == 0 ? 4 : 1),
                _ => throw new InvalidDataException($"Unsupported enemy speed for {Id:x2}.")
            },
            "underwater-palette" => ages && Id == 0 ? Read(debris + "@interac00", 8) & 7 : properties.Palette,
            "sound" => Read(debris + "@soundAndPriorityTable", Id * 2),
            "speed-raw" when Domain == VisualDomain.Part => Id switch
            {
                0x18 => Read("partCode18@state0", 6),
                0x19 => Read("partCode31@state0", 10),
                0x1a => Read("partCode1a@subid0@state0", 6),
                0x1c => Read("partCode1c@state0", 6),
                _ => throw new InvalidDataException($"Unsupported projectile speed for {Id:x2}.")
            },
            "speed-raw" => Id switch
            {
                0x0a => Read(debris + "@state0", 10),
                0x0f => Read("interactionCode0f@interac0f_state0", 17),
                0x91 => Read(bubble + "@state0", 15),
                0xa0 => Read(note + "@state0", 26),
                _ => throw new InvalidDataException($"Unsupported interaction speed for {Id:x2}.")
            },
            "initial-speed-z" => BinaryPrimitives.ReadInt16LittleEndian(rom.AsSpan(bindings[debris + "@interac0A"] + 1)),
            "gravity" => Domain == VisualDomain.Part ? Read("partCode12@state1", 12) : Read(debris + "@state1", 35),
            "frames" => Read($"partCode{Id:x2}@state0", 6),
            "turn-counter" => Read(bubble + "@state0", 19),
            "initial-turns" => Read(bubble + "@state0", 19) + 1,
            "turns" => Read(bubble + "@state1", 29),
            "duration" => Read(note + "@state0", 30),
            "left-angle" => Read(note + "@state0", 19),
            "right-angle" => Read(note + "@state0", 11),
            "start-y" => Read(era + "@state0", ages ? 21 : 24),
            "start-x" => Read(era + "@state0", ages ? 25 : 28),
            "enter-step" => Read(era + "@state1", 5),
            "target-x" => Read(era + "@state1", 8),
            "hold-updates" => Read(era + "@state1", 15),
            "exit-step" => Read(era + "@state3", 5),
            "exit-updates" => Read(era + "@state2", 9),
            "radius" => properties.RadiusX * (Id == 0x11 ? 2 : 1),
            "damage-quarters" => -properties.Damage & 255,
            "collision-mode" => rom[properties.Address + 1],
            "link-invincibility" => Read(damage, 1),
            "link-knockback" => Read(damage, 2),
            "shield-invincibility" => -(sbyte)Read("applyDamageToEnemyOrPart@damageTypeTable", 0x35),
            "shield-knockback" => Read(damage, 0x2a),
            "shield-sound" => Read("applyDamageToLink@soundEffects", Read(damage, 0x28) & 7),
            "sway" or "delays" => 0,
            _ => throw new InvalidDataException($"Unknown {Domain} {Id:x2} property {field}.")
        };
        return field switch
        {
            "sway" => string.Join(',', Enumerable.Range(0, 8).Select(i => (sbyte)Read(note + "@xOffsets", i))),
            "delays" => string.Join(',', rom.AsSpan(bindings["partCode45@initialTimeToAppear"], 4).ToArray()),
            "sound" or "left-angle" or "right-angle" or "start-y" or "start-x" or "target-x" or "collision-mode" => value.ToString("x2"),
            "speed-raw" when Id == 0xa0 => value.ToString("x2"),
            _ => value.ToString()
        };
    }
}
