using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadDarkRooms()
    {
        if (!_ages) return;
        int reward = _symbols["interactiondc_subid00"];
        int required = _rom[reward + 12], key = Word(reward + 15);
        var rows = new StringBuilder("# group\troom\torder\tkind\tid\tsubid\ty\tx\tparameter\trequired-count\ttreasure-object\tsource\n");
        foreach (var p in _placements)
        {
            if (p.Op == 8 && p.Id == 8)
                rows.Append($"{p.Group}\t{p.Room:x2}\t{p.Order}\thandler\t08\t{p.Sub:x2}\t-\t-\t{p.Position:x2}\t0\t-\tdarkRoomHandler.s:partCode08\n");
            else if (p.Op == 2 && p.Id == 0xdc && p.Sub == 0)
                rows.Append($"{p.Group}\t{p.Room:x2}\t{p.Order}\treward\tdc\t00\t{p.Y:x2}\t{p.X:x2}\t00\t{required}\t{_symbols.Treasures[(ushort)key]}\tmiscellaneous2.s:interactiondc_subid00\n");
        }
        Table("objects/dark_room_interactions", rows.ToString());

        rows.Clear().Append("# key\tvalue\n");
        void Value(string name, int value) => rows.Append($"{name}\t{value}\n");
        const int torch = 6;
        int column = Enumerable.Range(0, CollisionTypeCount).Single(i => CollisionBit("partActiveCollisions", torch, i) != 0);
        int mode = Operand("partData", torch * 8 + 1);
        int flags = Operand("treasureObjectData", (key >> 8) * 4);
        int spawn = _symbols["interactionCode60@spawnMode2"];
        Value("torch-item-effect", CollisionEffect(mode & 0x7f, column));
        Value("torch-collision-mode", mode);
        Value("fade-speed", Operand("darkenRoom", 8));
        Value("reward-spawn-mode", flags >> 4);
        Value("reward-grab-mode", flags & 7);
        Value("spawn-delay", _rom[spawn + 17]);
        Value("bounce-count", _rom[spawn + 28]);
        Value("gravity", _rom[spawn + 57]);
        Value("bounce-speed", unchecked((short)Word(spawn + 84)));
        Value("spawn-sound", _rom[spawn + 19]);
        Value("landing-sound", _rom[spawn + 74]);
        Value("above-screen-margin", Operand("objectGetZAboveScreen", 11));
        Value("above-screen-fallback", unchecked((sbyte)Operand("objectGetZAboveScreen", 16)));
        Table("objects/dark_room_constants", rows.ToString());
    }
}
