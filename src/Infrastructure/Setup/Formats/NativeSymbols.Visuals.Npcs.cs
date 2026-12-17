using System.Collections.Generic;
using System.IO;

namespace Oracles.Importer;

internal enum NpcOrigin : byte { Room, Parameterized, OldMan, Impa, Waiting, Family }
internal enum NpcImplementation : byte { Generic, Specialized, Event }

internal sealed record NpcVisual(NpcOrigin Origin, byte Group, byte Room, int Address, ushort Text, string Sprite,
    byte AnimationOverride, bool Face, NpcImplementation Implementation, NativeAnimation[] Directions);

internal sealed partial class NativeSymbols
{
    internal readonly List<NpcVisual> NpcVisuals = [];

    private void WriteNpcVisuals(BinaryWriter writer)
    {
        writer.Write7BitEncodedInt(NpcVisuals.Count);
        foreach (var npc in NpcVisuals)
        {
            writer.Write((byte)npc.Origin);
            writer.Write(npc.Group);
            writer.Write(npc.Room);
            writer.Write7BitEncodedInt(npc.Address);
            writer.Write(npc.Text);
            writer.Write(npc.Sprite);
            writer.Write(npc.AnimationOverride);
            writer.Write(npc.Face);
            writer.Write((byte)npc.Implementation);
            foreach (var direction in npc.Directions) direction.Write(writer);
        }
    }

    private void LoadNpcVisuals(BinaryReader reader)
    {
        int count = reader.Read7BitEncodedInt();
        for (int i = 0; i < count; i++)
        {
            var npc = new NpcVisual((NpcOrigin)reader.ReadByte(), reader.ReadByte(), reader.ReadByte(),
                reader.Read7BitEncodedInt(), reader.ReadUInt16(), reader.ReadString(), reader.ReadByte(),
                reader.ReadBoolean(), (NpcImplementation)reader.ReadByte(), new NativeAnimation[4]);
            for (int j = 0; j < npc.Directions.Length; j++) npc.Directions[j] = NativeAnimation.Read(reader);
            NpcVisuals.Add(npc);
        }
    }
}
