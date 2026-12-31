namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedBladeTrapSwordContactRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(4, 0x70);
                else root._seasonsGameplay!.DebugTravel(4, 0x38);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var room = rooms.CurrentRoom;
                world.Clear(); player.ClearNativeItemParents();
                // Isolate the native item-before-body collision on open floor.
                for (int y = 2; y <= 6; y++)
                for (int x = 2; x <= 8; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), 0xa0, 0, 0);
                player.WarpTo(new(40, 72)); player.Face(Vector2I.Up);
                player.Inventory.GiveTreasure(TreasureId.Sword, 1);
                player.Inventory.EquipA(TreasureId.None); player.Inventory.EquipB(TreasureId.Sword);
                var traps = new List<BladeTrapCharacter>();
                var native = SharedNativeEnemyReference(rooms, player, EnemyId.BladeTrap);
                native[0xcbca] = 0;
                native[0xcd00] = native[0xcdd1] = 1;
                native[0xd008] = ObjectDirection.Up;
                native.InitializeWalkingAnimation();
                native.SetNativeByte(ages ? 0xcc1b : 0xcc1a, 0x1a);
                for (int index = 0; index < 2; index++)
                {
                    var at = new Vector2(82, index == 0 ? 56 : 83);
                    var trap = new BladeTrapCharacter();
                    trap.Initialize(EnemyDefinitionDatabase.For(rooms.AssetRoot).Get(EnemyId.BladeTrap, 1), room,
                        at, world.Random, session.Sound.PlaySound);
                    var source = new EnemyHandlerRegistry(rooms.AssetRoot).ResolveHandler(EnemyId.BladeTrap, 1,
                        "bladeAndFlameTrap.s").CombatSource(index, 0, "bladeAndFlameTrap.s");
                    var adapter = new BladeTrapRoomEntity(trap, source, session.Sound.PlaySound);
                    world.EnemySlots.Bind(adapter, index); world.AddEntity(adapter); traps.Add(trap);
                    int slot = 0xd080 + index * 0x100;
                    native[slot] = 1; native[slot + 1] = EnemyId.BladeTrap; native[slot + 2] = 1;
                    native.Word(slot + 10, (int)at.Y * 256); native.Word(slot + 12, (int)at.X * 256);
                }
                var rng = world.Random.CaptureState(); native[0xff94] = rng.Rng1; native[0xff95] = rng.Rng2;
                var app = new ApplicationValidationFixture(root);
                for (int visit = 0; visit < 2; visit++)
                {
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    native.AdvanceEnemies(world.FrameCounter);
                }
                player.WarpTo(new(72, 72)); player.Face(Vector2I.Up);
                native.Word(0xd00c, 72 * 256); native.Word(0xd00a, 72 * 256);
                int hp = player.HealthQuarters, hpAddress = ages ? 0xc6aa : 0xc6a2;
                int update = 0; bool clink = false, recoil = false;
                void Compare()
                {
                    native.UpdateCombatFrame(world.FrameCounter, ++update == 1 ? 0x42 : 0);
                    Vector2 xy = new(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f);
                    clink |= native[0xd62d] != 0; recoil |= native[0xd02d] != 0;
                    FailIf(player.HealthQuarters != native.ReadNativeByte(hpAddress) ||
                        (clink && !recoil && player.HealthQuarters != hp) ||
                        player.PrecisePosition != xy,
                        $"{game}: blade trap clink update {update}: HP {player.HealthQuarters}/{native.ReadNativeByte(hpAddress)}, position {player.PrecisePosition}/{xy}.");
                    var physical = TasObjectSlots.Capture(session, player, true).Slots;
                    var child = physical["item"][0];
                    if (child.occupied == true)
                    {
                        FailIf(child.fields["knockback_counter"] is not int counter || counter != native[0xd62d],
                            $"{game}: native sword recoil counter differs on update {update}.");
                        if (native[0xd62d] != 0)
                            FailIf(child.fields["knockback_angle"] is not int angle || angle != native[0xd62c],
                                $"{game}: native sword recoil angle differs during active transfer.");
                        else
                            FailIf(child.fields.ContainsKey("knockback_angle"), "Stale sword recoil angle must not be captured.");
                    }
                    var slots = physical["enemy"];
                    for (int index = 0; index < traps.Count; index++)
                    {
                        int slot = 0xd080 + index * 0x100;
                        var trap = traps[index];
                        var captured = slots[index].fields;
                        FailIf(trap.InvincibilityCounter != unchecked((sbyte)native[slot + 0x2b]) ||
                            trap.NativeHitPending != ((native[slot + 0x2a] & 0x80) != 0) ||
                            Convert.ToInt32(captured["invincibility_counter"]) != native[slot + 0x2b] ||
                            Convert.ToInt32(captured["var3e"]) != native[slot + 0x3e] ||
                            trap.Position != new Vector2(native.Word(slot + 12) / 256f, native.Word(slot + 10) / 256f),
                            $"{game}: blade trap {index} update {update}: invincibility byte, JUST_HIT or movement differs from native.");
                    }
                }
                app.StepLogicalUpdates(1, Vector2.Up, ["item"], ["item"], batched, Compare);
                for (int visit = 0; visit < 16 && !recoil; visit++)
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched, afterUpdate: Compare);
                // The first Link update after transfer executes recoil, not body damage.
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched, afterUpdate: Compare);
                FailIf(!clink || !recoil || player.HealthQuarters != hp, $"{game}: original sword contact must clink and transfer recoil without damage.");
            });
        ValidateSharedBladeTrapBodyContactRom();
    }

    [Godot.IgnoreMember]
    private void ValidateSharedBladeTrapBodyContactRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (bool giant in new[] { false, true })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(4, 0x70);
                else root._seasonsGameplay!.DebugTravel(4, 0x38);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var room = rooms.CurrentRoom;
                world.Clear(); player.ClearNativeItemParents();
                for (int y = 2; y <= 6; y++)
                for (int x = 2; x <= 8; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), 0xa0, 0, 0);
                player.WarpTo(new(40, 72)); player.Face(Vector2I.Right);
                int id = giant ? EnemyId.GiantBladeTrap : EnemyId.BladeTrap;
                int subid = giant ? (ages ? 3 : 2) : 1;
                string handler = giant ? "giantBladeTrap.s" : "bladeAndFlameTrap.s";
                var native = SharedNativeEnemyReference(rooms, player, id);
                native[0xcbca] = 0;
                native[0xcd00] = native[0xcdd1] = 1;
                native[0xd008] = ObjectDirection.Right;
                native.InitializeWalkingAnimation();
                native.SetNativeByte(ages ? 0xcc1b : 0xcc1a, 0x1a);
                var at = giant ? new Vector2(64, ages ? 48 : 96) : new Vector2(104, 72);
                var definition = EnemyDefinitionDatabase.For(rooms.AssetRoot).Get(id, subid);
                var source = new EnemyHandlerRegistry(rooms.AssetRoot).ResolveHandler(id, subid, handler)
                    .CombatSource(0, 0, handler);
                EnemyCharacter trap;
                IRoomEntity adapter;
                if (giant)
                {
                    var character = new GiantBladeTrapCharacter();
                    character.Initialize(definition, room, at, world.Random);
                    trap = character;
                    adapter = new GiantBladeTrapRoomEntity(character, source, session.Sound.PlaySound);
                }
                else
                {
                    var character = new BladeTrapCharacter();
                    character.Initialize(definition, room, at, world.Random, session.Sound.PlaySound);
                    trap = character;
                    adapter = new BladeTrapRoomEntity(character, source, session.Sound.PlaySound);
                }
                world.EnemySlots.Bind(adapter, 0); world.AddEntity(adapter);
                const int slot = 0xd080;
                native[slot] = 1; native[slot + 1] = (byte)id; native[slot + 2] = (byte)subid;
                native.Word(slot + 10, (int)at.Y * 256); native.Word(slot + 12, (int)at.X * 256);
                var rng = world.Random.CaptureState(); native[0xff94] = rng.Rng1; native[0xff95] = rng.Rng2;
                var app = new ApplicationValidationFixture(root);
                int hpAddress = ages ? 0xc6aa : 0xc6a2;
                bool hit = false, consumed = false;
                for (int update = 0; update < 64 && !consumed; update++)
                {
                    app.StepLogicalUpdates(1, Vector2.Right, batched: batched);
                    native.UpdateCombatFrame(world.FrameCounter, 0x10);
                    bool pending = (native[slot + 0x2a] & 0x80) != 0;
                    FailIf(trap.NativeHitPending != pending || trap.Position != new Vector2(native.Word(slot + 12) / 256f,
                            native.Word(slot + 10) / 256f) || player.HealthQuarters != native.ReadNativeByte(hpAddress),
                        $"{game}: trap ${id:x2}:${subid:x2} body contact update {update}: hit {trap.NativeHitPending}/{pending}, " +
                        $"position {trap.Position}/{new Vector2(native.Word(slot + 12) / 256f, native.Word(slot + 10) / 256f)}; HP {player.HealthQuarters}/{native.ReadNativeByte(hpAddress)}.");
                    if (pending)
                    {
                        var link = TasObjectSlots.Capture(session, player, true).Slots["special"][0];
                        FailIf(!link.fields.TryGetValue("var2a", out var contact) ||
                            Convert.ToInt32(contact) != native[0xd02a],
                            $"{game}: trap actual incoming reaction mask {contact}/{native[0xd02a]}.");
                    }
                    consumed = hit && !pending;
                    hit |= pending;
                }
                FailIf(!hit || !consumed, $"{game}: trap ${id:x2}:${subid:x2} native body contact must set and consume JUST_HIT while trap AI runs.");
            });
    }
}
