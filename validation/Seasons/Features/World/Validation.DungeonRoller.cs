namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsDungeonRollerRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.DebugTravel(4, 0x1f);
            s.Memory.SetField("wDisabledObjects", 4); // isolate interactionCode7a from the Keese and Podoboos.
            var rollers = s.Entities.InteractionSlots.OccupiedSlots().Where(e => e.Entity.Node is DungeonRollerRoomEntity).ToArray();
            FailIf(rollers.Length != 2, "The $4:1f object list must allocate two rollers.");
            var roller = (DungeonRollerRoomEntity)rollers[0].Entity.Node;
            int at = 0xd040 + rollers[0].Index * 256;
            s.Link.WarpTo(new(76, 32));
            s.Link.Face(Vector2I.Right);
            s.Inventory.GiveTreasure(TreasureId.Bracelet, 1);
            s.Inventory.EquipA(TreasureId.Bracelet);
            var native = new BraceletRom(s.Room, s.Link.Position, 0, 0xff, game: OracleGame.Seasons);
            native.LoadSave(s.Save);
            native[at] = 1; native[at + 1] = 0x7a; native[at + 11] = 32; native[at + 13] = 88;
            native[0xd004] = 1;
            native[0xd024] = 0x80;
            native.SetNativeByte(s.Memory.FieldAddress("wInventoryA"), (byte)TreasureId.Bracelet);
            s.Entities.ObjectGraphics.ClearResidentHeaders();
            int headers = s.Memory.FieldAddress("wLoadedObjectGfx");
            for (int offset = 0; offset < 16; offset++) native.SetNativeByte(headers + offset, 0);
            byte header = InteractionGraphicsHeaders.For(s.Room.AssetRoot).Get(InteractionId.Roller,0);
            FailIf(roller.NativeAnimationCounter != native[at + 0x20] || roller.NativeAnimationParameter != native[at + 0x21],
                "Roller allocation must leave native animation bytes zero before the first visit.");
            bool pushed = false, returned = false;
            for (int tick = 0; tick < 200; tick++)
            {
                bool pushing = tick > 0 && !pushed;
                var previous = roller.Position;
                app.StepLogicalUpdates(1, pushing ? Vector2.Right : Vector2.Zero, held: pushing ? ["attack"] : [], pressed: tick == 1 ? ["attack"] : []);
                // feed the interaction pass the same approach, after Link and his bracelet parent update.
                native.Word(0xd00c, (int)((pushing ? previous.X - 11 : s.Link.Position.X) * 256));
                native.Word(0xd00a, (int)(s.Link.Position.Y * 256));
                native.SetNativeByte(s.Memory.FieldAddress("wLinkAngle"), pushing ? (byte)8 : (byte)255);
                native.SetNativeByte(s.Memory.FieldAddress("wBraceletGrabbingNothing"), s.Memory.ReadField("wBraceletGrabbingNothing"));
                native.AdvanceInteractions(s.FrameCounter);
                if (tick == 0)
                    FailIf(!Enumerable.Range(0,8).Any(slot => s.Memory.ReadWramByte(headers + slot * 2) == header) ||
                        !Enumerable.Range(0,8).Any(slot => native.ReadNativeByte(headers + slot * 2) == header),
                        "The real roller state-zero dispatch must admit its native graphics header.");
                FailIf(roller.State != native[at + 4] || roller.PushWait != native[at + 6] || roller.ReturnWait != native[at + 7] ||
                    roller.NativeAnimationCounter != native[at + 0x20] || roller.NativeAnimationParameter != native[at + 0x21] ||
                    roller.Position.X != native.Word(at + 12) / 256f,
                    $"Roller tick {tick}: state {roller.State}/{native[at + 4]}, waits {roller.PushWait},{roller.ReturnWait}/{native[at + 6]},{native[at + 7]}, x {roller.Position.X}/{native.Word(at + 12) / 256f}, Link {s.Link.Position}, grab {s.Memory.ReadField("wBraceletGrabbingNothing"):x2}.");
                if (!pushed && roller.State == 1 && roller.Position.X == 104)
                {
                    pushed = true;
                    s.Link.WarpTo(new(56, 32));
                }
                else if (pushed && roller.State == 1 && roller.Position.X == 88) { returned = true; break; }
            }
            FailIf(!pushed || !returned, "A held Bracelet must move the $4:1f roller a tile and it must return after release.");
            foreach (var room in new[] { 0x20, 0x37 })
            {
                s.DebugTravel(4, room);
                app.StepLogicalUpdates(1, Vector2.Zero);
                FailIf(s.Entities.Entities<DungeonRollerRoomEntity>().Count != 2, $"$4:{room:x2} must construct its two source rollers.");
            }
        }
        finally { root.Free(); }
        ValidateAgesDungeonRollerInitializationRom();
    }

    [Godot.IgnoreMember]
    private void ValidateAgesDungeonRollerInitializationRom()
    {
        WithGameplayCheckpoint(OracleGame.Ages, (root, batched) =>
        {
            root.LoadDebugRoom(6, 0x68);
            var session = root._gameplaySession!;
            var rooms = session.Rooms;
            var world = session.Entities;
            var player = root._scene.Player;
            world.Clear();
            player.WarpTo(new(56, 41));
            // The common roller handler is present in Ages; use a staged placement.
            const int id = InteractionId.Roller;
            const int subid = 2;
            var source = new NativeObjectInstruction(0, 4, 2, true, 0, id, subid, 72, 152, 0, 0, 0, 0xff, "Ages roller fixture");
            var factory = SomariaPrivate<IRoomEntityFactory>(world, "_factory");
            var actor = factory.CreateStreamInteraction(source, rooms.CurrentRoom, EnemyPlacementContext.Unrestricted)!;
            world.AddEntity(actor);
            var roller = (DungeonRollerRoomEntity)actor.Node;
            int at = 0xd040 + world.InteractionSlot(roller) * 0x100;
            var native = new BraceletRom(rooms.CurrentRoom, player.Position, 0, 0xff, game: OracleGame.Ages);
            native.LoadSave(rooms.SaveData);
            native[at] = 1; native[at + 1] = (byte)id; native[at + 2] = subid;
            native[at + 11] = 72; native[at + 13] = 152;
            native[0xd004] = 1;
            native[0xd024] = 0x80;
            void Compare()
            {
                FailIf(roller.State != native[at + 4] || roller.NativeAnimationCounter != native[at + 0x20] ||
                    roller.NativeAnimationParameter != native[at + 0x21] || roller.Visible != ((native[at + 0x1a] & 0x80) != 0),
                    $"Ages staged roller state {roller.State}/{native[at+4]}, animation {roller.NativeAnimationCounter}/{native[at+0x20]}, parameter {roller.NativeAnimationParameter}/{native[at+0x21]}.");
            }
            Compare();
            var app = new ApplicationValidationFixture(root);
            for (int visit = 0; visit < 4; visit++)
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    native.AdvanceInteractions(world.FrameCounter);
                    Compare();
                });
            FailIf(roller.State != 1 || roller.NativeAnimationCounter == 0, "Ages original handler must initialize animation on its first eligible visit.");
        });
    }
}
