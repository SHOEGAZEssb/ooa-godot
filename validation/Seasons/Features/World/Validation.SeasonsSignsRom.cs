namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsSignsRom() => WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
    {
        const int group = 3, room = 0xa9, attack = 1, up = 0x40;
        var s = root._seasonsGameplay!;
        var app = new ApplicationValidationFixture(root);
        var slots = s.Entities.InteractionSlots;
        var graphics = LoadSeasonsNpcGraphics(0x30);
        var sounds = s.Sound.AttachPlayRequestAudit();
        s.Inventory.EquipA(0);
        BraceletRom rom = null!;
        int tick = 0;
        foreach (var (count, text) in new (byte, int)[] { (0,0x3e23), (1,0x3e24), (19,0x3e24),
            (20,0x3e25), (49,0x3e25), (50,0x3e26), (89,0x3e26), (90,0x3e27), (99,0x3e27) })
        {
            Enter(count);
            Talk(text, count);
            Step(5);
            Talk(text - 8, count);
            Step(5);
        }

        Enter(255);
        while (s.Entities.InteractionSlotAvailable)
        {
            int at = 0xd040 + slots.FindFree() * 256;
            s.Entities.AddEntity(new NativeCategoryProbe(NativeObjectPool.Interaction));
            rom[at] = rom[at + 4] = 1;
            rom[at + 1] = 0x4c;
            rom[at + 2] = 9; // inert vases occupy the remaining ROM slots.
        }
        Reward(255);
        Step(48);
        FailIf(s.Inventory.UnappraisedRingCount != 0 || s.Save.HasRoomFlag(group, room, 0x20),
            "Full interaction pool awarded the Sign Ring or committed ROOMFLAG_ITEM.");
        Talk(0x3e22);
        Step(5);
        Enter(100);
        Reward(100);
        Text(0x0054);
        Step(80);
        FailIf(s.Inventory.UnappraisedRingCount != 1 || s.Inventory.UnappraisedRingAt(0) != 0x77 ||
            !s.Save.HasRoomFlag(group, room, 0x20), "Sign Ring $37 did not commit on pickup.");
        Talk(0x3e22);
        Step(5);
        Enter(100, revisit: true);
        Talk(0x3e28);
        Step(5);
        Talk(0x3e22);
        Step(5);

        void Enter(byte count, bool revisit = false)
        {
            s.Save.WriteField("wTotalSignsDestroyed", count);
            s.LoadRoom(room, 0, group: group);
            var start = new Vector2(0x28, 0x48);
            s.Link.WarpTo(start);
            s.Link.Face(Vector2I.Up);
            var prior = rom;
            rom = new BraceletRom(s.Room, start, ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
            if (revisit)
            {
                for (int at = 0xc5b0; at < 0xcb00; at++) rom.SetNativeByte(at, prior.ReadNativeByte(at));
            }
            else rom.LoadSave(s.Save);
            rom.SetNativeByte(0xcc49, group);
            rom.SetNativeByte(0xcc4c, room);
            rom.SetNativeByte(0xcd00, 1);
            rom.InitializeWalkingAnimation();
            rom.SetResidentObjectGraphics(1, 7);
            rom.SetResidentObjectGraphics(2, 8);
            rom.SetResidentObjectGraphics(3, 0x66);
            rom.ParseObjectAddress(0x6663); // $11:6663 group1Mapa9ObjectData
            sounds.Clear();
            tick = 0;
            Step(5);
            Step(20, up);
            Step(2);
            var npc = (SeasonsTalkNpcRoomEntity)slots.Resolve(2)!;
            FailIf(npc.Npc.Record.SubId != 0x26 || rom[0xd241] != 0x30 || rom[0xd242] != 0x26 ||
                npc.FindTalkTarget(s.Link) == null || npc.Npc.BlocksLinkCenter(s.Link.PrecisePosition),
                $"$3:a9 missing reachable $30:$26 at Link {s.Link.Position}.");
            var pose = SomariaPrivate<List<NpcCharacterAnimationFrame>>(npc.Npc, "CurrentAnimation")[npc.Npc.CurrentAnimationFrame];
            CompareSeasonsInteractionPixels(rom, graphics.Graphics, pose.Texture, pose.Offset, 0xd240,
                "$3:a9 signs Subrosian", graphics.TileBase);
        }

        void Reward(byte count)
        {
            Talk(0x3e20, count);
            Step(40);
            FailIf(!s.Menus!.FakeReset.IsActive, "$30:$26 failed to suspend the room for $09.");
            Step(180);
            Text(0x3e21);
            Step(32);
        }

        void Talk(int id, int count = 0)
        {
            Step(1, attack);
            Text(id, count);
        }

        void Text(int id, int count = 0)
        {
            for (int i = 0; i < 120 && !s.Dialogue.IsOpen; i++) Step(1);
            FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != id ||
                count != 0 && !s.Dialogue.CurrentMessage.Contains($"{count} signs", StringComparison.Ordinal),
                $"$30:$26 update {tick} expected TX_{id:x4}, count {count}, got TX_{s.Dialogue.SourceTextId:x4} {s.Dialogue.CurrentMessage}.");
            // dismiss both text boxes at the same object boundary.
            s.Dialogue.Close();
            rom.SetNativeByte(0xcba0, 0);
        }

        void Step(int updates, int keys = 0)
        {
            string[] buttons = keys == attack ? ["attack"] : [];
            app.Step(updates, keys == up ? Vector2.Up : Vector2.Zero, buttons, buttons, batched, () =>
            {
                tick++;
                if (rom[0xcbcb] != 0) rom.AdvanceScriptMenu();
                if (rom[0xcbcb] == 0) rom.UpdateLinkItems(tick, keys, interactions: true);
                void Compare(string field, int actual, int expected) =>
                    FailIf(actual != expected, $"$3:a9 $30:$26 update {tick} signs {rom[0xc626]} {field} ${actual:x}/ROM ${expected:x}.");
                Compare("Y", (int)s.Link.Position.Y, rom[0xd00b]);
                Compare("flags", s.Save.GetRoomFlags(group, room), rom[0xc8a9]);
                Compare("input", s.DisabledObjects, rom.ReadNativeByte(0xcca4));
                Compare("menu lock", s.Memory.ReadField("wMenuDisabled"), rom.ReadNativeByte(0xcc02));
                Compare("menu", s.Menus!.FakeReset.IsActive ? 9 : 0, rom[0xcbcb]);
                Compare("wait", ((SeasonsTalkNpcRoomEntity)slots.Resolve(2)!).ReadByte(0x46), rom[0xd246]);
                Compare("text", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                    rom[0xcba0] == 0 ? 0 : rom.Word(0xcba2) - 0x400);
                if ((rom[0xc8a9] & 0x20) == 0)
                {
                    Compare("branch", s.Memory.ReadField("wTmpcfc0"), rom[0xcfc0]);
                    Compare("BCD", s.Memory.ReadWramByte(0xcba8) | s.Memory.ReadWramByte(0xcba9) << 8, rom.Word(0xcba8));
                }
                var pickup = s.Entities.Entities<GroundTreasurePickup>().SingleOrDefault();
                Compare("ring slot", pickup == null ? 0 : s.Entities.InteractionSlot(pickup),
                    rom[0xd340] != 0 && rom[0xd341] == 0x60 ? 3 : 0);
                Compare("ring", s.Save.ReadWramByte(0xc5c0), rom[0xc5c0]);
                Compare("SND_GETSEED", sounds.RequestsFor(0x5e), rom.Sounds.Count(id => id == 0x5e));
            });
        }
    });
}
