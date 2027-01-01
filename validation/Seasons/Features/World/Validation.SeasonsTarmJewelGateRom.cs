namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsTarmJewelGateRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            const int group = 0, room = 0x63, stream = 0x6a97, gate = 0xd340;
            const int inserted = 0xc6e1, flags = 0xc763, treasures = 0xc69b, text = 0xcba0;
            const int mask = 0xcca4, menu = 0xcc02, forceState = 0xcc4f, openedFlag = 0x80;
            int[] sockets = [0x24, 0x34, 0x6c, 0x7c];
            byte[] gateTiles = [0x14, 0x15, 0x24, 0x25];
            s.Inventory.EquipA(0);
            s.Save.WriteField("wInsertedJewels", 0);
            s.Save.SetRoomFlag(group, room, openedFlag, false);
            foreach (int i in Enumerable.Range(0, 4))
                s.Inventory.GiveTreasure(SeasonsTreasureId.RoundJewel + i, 0);

            BraceletRom rom = null!;
            int tick = 0;
            void Enter(Vector2 start, int direction)
            {
                s.LoadRoom(room, 0, group: group);
                s.Link.WarpTo(start);
                s.Link.Face(direction == ObjectDirection.Up ? Vector2I.Up : Vector2I.Right);
                rom = new BraceletRom(s.Room, start, direction, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.InitializeWalkingAnimation();
                rom.SetNativeByte(0xcc49, group);
                rom.SetNativeByte(0xcc4c, room);
                rom.SetNativeByte(0xcd00, 1);
                rom.ParseObjectAddress(stream);
            }

            void Stage(Vector2 position, int direction)
            {
                s.Link.WarpTo(position);
                s.Link.Face(direction == ObjectDirection.Up ? Vector2I.Up : Vector2I.Right);
                rom.Word(0xd00a, (int)position.Y * 256);
                rom.Word(0xd00c, (int)position.X * 256);
                rom[0xd008] = (byte)direction;
            }

            void Step()
            {
                app.Step(1, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    rom.UpdateLinkItems(s.FrameCounter, 0, interactions: true);
                    tick++;
                    void Compare(string name, int actual, int expected) =>
                        FailIf(actual != expected, $"Tarm gate update {tick}: {name} ${actual:x}/ROM ${expected:x}.");
                    Compare("inserted jewels", s.Save.ReadField("wInsertedJewels"), rom[inserted]);
                    Compare("unspent jewels", Enumerable.Range(0, 4).Sum(i =>
                        s.Inventory.HasTreasure(SeasonsTreasureId.RoundJewel + i) ? 1 << (i + 4) : 0), rom[treasures] & 0xf0);
                    Compare("room flag80", s.Save.GetRoomFlags(group, room) & openedFlag, rom[flags] & openedFlag);
                    Compare("object mask", s.DisabledObjects, rom[mask]);
                    Compare("menu mask", s.Memory.ReadField("wMenuDisabled"), rom[menu]);
                    Compare("forced Link state", s.Memory.ReadField("wLinkForceState"), rom[forceState]);
                    Compare("text", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                        rom[text] != 0 ? rom.Word(0xcba2) - 0x400 : 0);
                    if (rom[gate] == 0)
                        FailIf(s.Entities.InteractionSlots.Resolve(3) is SeasonsJewelGate, "Deleted native gate remains in its slot.");
                    else
                    {
                        FailIf(s.Entities.InteractionSlots.Resolve(3) is not SeasonsJewelGate, "Gate did not retain the native interaction slot.");
                        foreach (int offset in new[] { 4, 5, 6 })
                            Compare($"gate +{offset:x2}", s.Memory.ReadWramByte(gate + offset), rom[gate + offset]);
                    }
                    var jewels = s.Entities.EntityAdapters<SeasonsInsertedJewel>().ToArray();
                    int nativeJewels = 0;
                    for (int slot = 2; slot < 16; slot++)
                    {
                        int at = 0xd040 + slot * 256;
                        if (rom[at] == 0 || rom[at + 1] != SeasonsInteractionId.Jewel) continue;
                        nativeJewels++;
                        var jewel = s.Entities.InteractionSlots.Resolve(slot) as SeasonsInsertedJewel ??
                            throw new InvalidOperationException($"Native jewel at {at:x4} has no port slot owner.");
                        Compare("graphic subid", jewel.Npc.Record.SubId, rom[at + 2]);
                        if (rom[at + 4] != 0)
                        {
                            Compare("graphic x", (int)jewel.Npc.Position.X, rom[at + 0x0d]);
                            Compare("graphic y", (int)jewel.Npc.Position.Y, rom[at + 0x0b]);
                        }
                    }
                    Compare("graphic count", jewels.Length, nativeJewels);
                    foreach (byte tile in gateTiles)
                        Compare($"layout {tile:x2}", s.Room.GetMetatile(OracleRoomData.MetatileCenter(tile)), rom[0xcf00 + tile]);
                });
            }

            Enter(new(sockets[0], 0x30), ObjectDirection.Right);
            Step();
            Step();
            FailIf(s.Save.ReadField("wInsertedJewels") != 0, "A sideways-facing Link cannot insert a jewel.");
            for (int i = 0; i < sockets.Length; i++)
            {
                Stage(new(sockets[i], 0x30), ObjectDirection.Up);
                for (int j = 0; j < 240; j++)
                {
                    Step();
                    if (s.Dialogue.IsOpen)
                    {
                        FailIf(s.Dialogue.SourceTextId != 0x3600, "Wrong jewel insertion dialogue.");
                        s.Dialogue.Close();
                        rom.SetNativeByte(text, 0);
                    }
                    if ((s.Save.ReadField("wInsertedJewels") & (1 << i)) != 0 && s.DisabledObjects == 0) break;
                }
                FailIf(s.DisabledObjects != 0 || (s.Save.ReadField("wInsertedJewels") & (1 << i)) == 0,
                    $"Socket {i} did not consume its jewel and release control.");
                Step();
            }
            FailIf(!s.Save.HasRoomFlag(group, room, openedFlag) || gateTiles.Any(tile =>
                s.Room.GetMetatile(OracleRoomData.MetatileCenter(tile)) != 0xad), "Final jewel did not open the gate.");
            // Re-entry uses the imported room-specific tile change and recreates the four static jewels.
            Enter(new(sockets[0], 0x30), ObjectDirection.Right);
            Step();
            Step();
            FailIf(s.Entities.InteractionSlots.Resolve(3) is SeasonsJewelGate ||
                s.Entities.EntityAdapters<SeasonsInsertedJewel>().Count() != 4 ||
                gateTiles.Any(tile => s.Room.GetMetatile(OracleRoomData.MetatileCenter(tile)) != 0xad),
                "Opening and all four jewels must survive re-entry.");
        });
    }
}
