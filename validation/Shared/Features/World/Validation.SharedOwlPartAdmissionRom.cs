namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedOwlPartAdmissionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(1, 0x80);
                else root._seasonsGameplay!.LoadRoom(0x9e, 1);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                var owl = world.Entities<OwlStatueRoomEntity>().Single();
                int sub = ages ? 0x06 : 0x14;
                var point = ages ? new Vector2(56, 56) : new Vector2(104, 56);
                FailIf(owl.Position != point || owl.Visible,
                    $"{game}: native room stream must allocate its actual hidden owl before state zero.");
                byte originalTile = room.GetMetatile(point);
                ulong visibleTile = OracleGraphicsCache.PixelHash(room.BuildMimickedMetatileTexture(point).GetImage());
                world.ObjectGraphics.ClearResidentHeaders();
                int headerAddress = memory.FieldAddress("wLoadedObjectGfx");
                var native = SharedNativeEnemyReference(rooms, player, 0x5a);
                for (int i = 0; i < 16; i++) native.SetNativeByte(headerAddress + i, 0);
                int slot = world.PartSlots.RequireIndex(owl);
                int at = 0xd0c0 + slot * 256;
                native[at] = 1; native[at + 1] = PartId.OwlStatue; native[at + 2] = (byte)sub;
                native[at + 11] = (byte)point.Y; native[at + 13] = (byte)point.X;
                int packed = room.GetPackedPosition(point);
                byte header = PartGraphicsHeaders.For(rooms.AssetRoot).Get(PartId.OwlStatue);
                FailIf(header != (ages ? 0x74 : 0x59), $"{game}: partData $13 native graphics header differs.");
                var app = new ApplicationValidationFixture(root);
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                native.AdvanceParts();
                FailIf(!world.PartSlots.NativeEnabledKnown(slot) || memory.ReadWramByte(at) != native[at] ||
                    owl.NativeSubId != native[at + 2] || owl.NativeState != native[at + 4],
                    $"{game}: owl native enabled/identity/state differs.");
                var physical = TasObjectSlots.Capture(session, player, true).Slots["part"][slot];
                foreach (var (field,offset) in new (string,int)[] { ("visible_flags",0x1a), ("oam_flags",0x1c) })
                    FailIf(!physical.fields.TryGetValue(field,out var render)||Convert.ToInt32(render)!=native[at+offset],
                        $"{game}: owl actual {field} differs.");
                FailIf(native[at + 4] != 1 || !owl.Visible || owl.ElapsedUpdates != 1 ||
                    room.GetMetatile(point) != native[0xcf00 + packed] ||
                    room.GetTerrainInfo(point).Collision != native[0xce00 + packed] ||
                    originalTile == room.GetMetatile(point) ||
                    OracleGraphicsCache.PixelHash(room.BuildMimickedMetatileTexture(point).GetImage()) != visibleTile,
                    $"{game}: owl state zero must make the actual tile solid without redrawing its background.");
                FailIf(!Enumerable.Range(0, 8).Any(i => memory.ReadWramByte(headerAddress + i * 2) == header) ||
                    !Enumerable.Range(0, 8).Any(i => native.ReadNativeByte(headerAddress + i * 2) == header),
                    $"{game}: native owl cold graphics header missing from residency.");
            });
    }
}
