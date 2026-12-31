
namespace Oracles;

public sealed partial class ValidationRoot
{
    private (WallmasterCharacter Hand, WallmasterRoomEntity Adapter, EnemyStatusRom Native)
        PrepareWallmasterIdentityRom(bool batched)
    {
        ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x12);
        _inventory.EquipA(0); _inventory.EquipB(0);
        var spawner = _entities.Entities<WallmasterCharacter>().Single();
        foreach (var other in _entities.EntityAdapters<IRoomEntity>().Where(a => !ReferenceEquals(a.Node, spawner)).ToArray())
            _entities.RetireEntity(other);
        var floor = Enumerable.Range(0, _currentRoom.WidthInTiles * _currentRoom.HeightInTiles)
            .Select(i => new Vector2(i % _currentRoom.WidthInTiles * 16 + 8, i / _currentRoom.WidthInTiles * 16 + 8))
            .Where(p => p.Y > 32 && p.X > 32 && p.Y < _currentRoom.Height - 32 && p.X < _currentRoom.Width - 32)
            .First(p => _currentRoom.GetTerrainInfo(p).Collision == 0 && new[] { p, p + Vector2.Up * 16, p + Vector2.Down * 16 }
                .All(at => !_collision.Collides(at) && _currentRoom.GetTerrainInfo(at).Hazard == HazardType.None));
        _player.WarpTo(floor, recordSafe: false); _player.BeginCutsceneControl();
        var native = new EnemyStatusRom(_currentRoom, _saveData, _random.Calls);
        native[0xcc08] = ValidationRom.LoadCleanUs().Span[0xfdd4b + 0x28 * 4];
        native[0xd080] = 1; native[0xd081] = 0x28; native[0xd082] = 1;
        native.Update(_entities.FrameCounter, floor); // original subid-$01 state zero.
        FailIf(native[0xd084] != 8, "Original Wallmaster hand state zero must enter state $08.");
        int wait = 0;
        while (spawner.Child?.State != WallmasterState.Falling && wait++ < 512)
            StepGameplayUpdates(1, Vector2.Zero, batched: batched);
        var hand = spawner.Child ?? throw new InvalidOperationException("Wallmaster did not allocate its hand.");
        var adapter = _entities.EntityAdapters<WallmasterRoomEntity>().Single(e => ReferenceEquals(e.Node, hand));
        FailIf(hand.State != WallmasterState.Falling, "Actual room $4:$12 spawner must start a falling hand.");
        // This fixture compares the allocated subid-$01 hand's collision identity.
        native.Update(_entities.FrameCounter, floor);
        FailIf(native[0xd0a4] != 0xb5 || native[0xd0a5] != 0x25 ||
            native[0xd0a6] != 6 || native[0xd0a7] != 6,
            $"Original wallmaster_state8 must write collision $b5/mode $25/radii $06,$06; got ${native[0xd0a4]:x2}.");
        var away = Enumerable.Range(0, _currentRoom.WidthInTiles * _currentRoom.HeightInTiles)
            .Select(i => new Vector2(i % _currentRoom.WidthInTiles * 16 + 8, i / _currentRoom.WidthInTiles * 16 + 8))
            .First(p => p.DistanceTo(floor) > 48 && !_collision.Collides(p) && _currentRoom.GetTerrainInfo(p).Hazard == HazardType.None);
        _player.WarpTo(away, recordSafe: false);
        return (hand, adapter, native);
    }

    [Godot.IgnoreMember]
    private void ValidateWallmasterScrollAdmissionRom()
    {
        WithGameplayCheckpoint(OracleGame.Ages, (root, _) =>
        {
            var session = root._gameplaySession!;
            var rooms = session.Rooms;
            var world = session.Entities;
            var player = root._scene.Player;
            var room = rooms.GetRoom(4, 0x12);
            var floor = Enumerable.Range(0, room.WidthInTiles * room.HeightInTiles)
                .Select(i => new Vector2(i % room.WidthInTiles * 16 + 8, i / room.WidthInTiles * 16 + 8))
                .First(p => room.GetTerrainInfo(p).Collision == 0);
            player.WarpTo(floor, recordSafe: false);
            world.Clear();
            world.BeginScreenTransition(4, room, Vector2.Right * room.Width, player);
            var adapter = world.EntityAdapters<WallmasterRoomEntity>().Single();
            var hand = (WallmasterCharacter)adapter.Node;
            foreach (var actor in world.EntityAdapters<IRoomEntity>().Where(actor => actor != adapter).ToArray())
                world.RetireEntity(actor);
            rooms.RuntimeState.SetField("wScrollMode", 8);
            int slot = world.EnemySlots.IndexOf(adapter);
            int at = 0xd080 + slot * 0x100;
            var placement = new BraceletRom(room, player.PrecisePosition, ObjectDirection.Up, session.Inventory.ActiveRing);
            placement.LoadSave(rooms.SaveData);
            placement[0xcc05] = 2; placement[0xcd00] = 0;
            placement.GeneratePlacementBuffer();
            placement.ParseObjectAddress(0x66c6); // original group4Map12ObjectData
            FailIf(placement[at + 1] != EnemyId.Wallmaster || world.EnemySlots.ReadPublishedEnabled(adapter) != placement[at],
                "Wallmaster placement must preserve the original checked enabled byte.");
            var seed = world.Random.CaptureState();
            var native = new BraceletRom(room, player.PrecisePosition, ObjectDirection.Up, session.Inventory.ActiveRing);
            native.LoadSave(rooms.SaveData);
            native[0xcd00] = 8; native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
            native[at] = 1; native[at+1] = EnemyId.Wallmaster; native[at+2] = 0;
            native.Word(at+10, (int)(hand.Position.Y * 256)); native.Word(at+12, (int)(hand.Position.X * 256));
            for(int visit = 1; visit <= 185; visit++)
            {
                if(visit == 3)
                {
                    world.FinishScreenTransition();
                    rooms.RuntimeState.SetField("wScrollMode",1); native[0xcd00] = 1;
                }
                native.AdvanceEnemies(visit);
                using(var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player))
                    while(pass.MoveNext()) { }
                var rng = world.Random.CaptureState();
                FailIf(hand.InitializationPending || hand.Visible || hand.Counter != native[at+6] ||
                    hand.Health != native[at+0x29] || (int)hand.State != native[at+4] ||
                    (visit <= 2 && hand.Counter != 180) ||
                    rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95],
                    $"Wallmaster scroll visit {visit}: counter {hand.Counter}/{native[at+6]}, HP {hand.Health}/{native[at+0x29]}, RNG {rng.Rng1:x2}{rng.Rng2:x2}/{native[0xff94]:x2}{native[0xff95]:x2}.");
                for (int childSlot = 0; childSlot < 16; childSlot++)
                {
                    if (childSlot == slot) continue;
                    int childAt = 0xd080 + childSlot * 256;
                    var child = world.EnemySlots.At(childSlot)?.Node as WallmasterCharacter;
                    FailIf((child is not null) != (native[childAt] != 0),
                        $"Wallmaster visit {visit}: physical child allocation differs in slot {childSlot}.");
                    if (child is null) continue;
                    FailIf(world.EnemySlots.ReadPublishedEnabled(world.EnemySlots.At(childSlot)!) != native[childAt] ||
                        child.Record.SubId != native[childAt+2] || (int)child.State != native[childAt+4] ||
                        child.Health != native[childAt+0x29] || child.Counter != native[childAt+6] ||
                        child.ZFixed != (short)(native[childAt+14] | native[childAt+15] << 8) ||
                        (int)(child.Position.X * 256) != (native[childAt+12] | native[childAt+13] << 8) ||
                        (int)(child.Position.Y * 256) != (native[childAt+10] | native[childAt+11] << 8),
                        $"Wallmaster visit {visit}: child state/health/position differs from native slot {childSlot}.");
                }
            }
            FailIf(hand.Child is null || hand.Child.State != WallmasterState.Falling, "Native spawner must retain its own page and allocate a falling hand.");
        });
    }

    [Godot.IgnoreMember]
    private void ValidateWallmasterCollisionIdentityRom()
    {
        foreach (bool batched in new[] { false, true })
        foreach (int repeat in new[] { 0, 1 })
        {
            var (hand, adapter, native) = PrepareWallmasterIdentityRom(batched);
            bool paused = false;
            var previousText = _entities.TextActiveSource;
            _entities.TextActiveSource = () => paused;
            void CompareIdentity()
            {
                if (hand.NativeVisibleFlags is int flags)
                    FailIf(flags != native[0xd09a],$"Wallmaster actual draw flags {flags}/{native[0xd09a]}.");
                FailIf(adapter.DimitriCollisionType != (native[0xd0a4] & 0x7f),
                    $"Wallmaster live collision identity: port=${adapter.DimitriCollisionType:x2}, ROM=${native[0xd0a4]:x2}, state={hand.State}, counter={hand.Counter}, batch={batched}, repeat={repeat}.");
            }
            void Step(int count, Vector2 movement = default) =>
                StepGameplayUpdates(count, movement, batched: batched, afterUpdate: () =>
                {
                    native[0xcba0] = paused ? (byte)1 : (byte)0;
                    native.Update(_entities.FrameCounter, _player.Position);
                    CompareIdentity();
                    // Link/item execution is outside this enemy fixture. The
                    // actual gameplay Link pose is the collision input here.
                    native[0xd024] = 0x80; native[0xd026] = native[0xd027] = 6;
                    native.ResolveLinkCollisions();
                });
            try
            {
                CompareIdentity();
                int wait = 0;
                while (hand.State != WallmasterState.Grounded && wait++ < 128) Step(1);
                FailIf(hand.State != WallmasterState.Grounded || hand.Counter != 30 || native[0xd086] != 30,
                    "Native and runtime falling hands must reach the 30-update ground window.");
                Step(28);
                FailIf(hand.Counter != 2 || native[0xd0a4] != 0xb5, "Ground counter $02 must still borrow collision identity $35.");
                paused = true; Step(2); paused = false;
                FailIf(hand.Counter != 2 || native[0xd086] != 2, "Text must preserve the identity-change boundary.");
                Vector2 approach = hand.Position + Vector2.Up * 13;
                FailIf(_collision.Collides(approach) || _collision.Collides(approach + Vector2.Down * 2),
                    "Late-grab control must approach through the room's actual open collision geometry.");
                _player.WarpTo(approach, recordSafe: false); _player.EndCutsceneControl();
                Step(1, Vector2.Down);
                FailIf(hand.Counter != 1 || native[0xd0a4] != 0xa8,
                    "The counter-$01 update must restore enabled collision identity $28.");
                FailIf(_player.CutsceneControlled || (native[0xd0aa] & 0x80) != 0,
                    "Wallmaster identity $28 must reject a normal Link approach on the counter-$01 update.");
                Step(2);
                FailIf(_player.CutsceneControlled || hand.State != WallmasterState.Rising,
                    "The weapon-vulnerable rising hand must not recapture Link.");
                // retire an active hand, then repeat through a fresh actual
                // room load on the next row instead of retaining its identity.
                _entities.Clear(); native[0xd080] = 0; Step(2);
                FailIf(_entities.Entities<WallmasterCharacter>().Count != 0,
                    "Room cancellation must retire the hand and its identity owner.");
            }
            finally { _entities.TextActiveSource = previousText; }
        }
        ReinitializeGameplayForValidation();
    }

    [Godot.IgnoreMember]
    private void ValidateWallmasterBiggoronMaskRom()
    {
        foreach (bool batched in new[] { false, true })
        foreach (bool late in new[] { false, true })
        {
            var (hand, _, native) = PrepareWallmasterIdentityRom(batched);
            int wait = 0;
            void Step(int count) => StepGameplayUpdates(count, Vector2.Zero, batched: batched,
                afterUpdate: () => native.Update(_entities.FrameCounter, _player.Position));
            while (hand.State != WallmasterState.Grounded && wait++ < 128) Step(1);
            if (late) Step(29);
            FailIf(native[0xd0a4] != (late ? 0xa8 : 0xb5),
                "Biggoron control must use the identity written by original Wallmaster AI, never supplied $a9.");
            // declared open combat patch/health isolate controller dispatch;
            // the preceding identity transition executes independently in ROM.
            byte floor = _currentRoom.GetMetatile(hand.Position);
            for (int y = 8; y < _currentRoom.Height; y += 16)
            for (int x = 8; x < _currentRoom.Width; x += 16)
                _currentRoom.SetPositionTileAndCollision(new(x, y), floor, null, 0);
            _player.EndCutsceneControl(); _player.WarpTo(new(80, 64), recordSafe: false); _player.Face(Vector2I.Up);
            hand.Position = new(99, 66); hand.Health = 40; hand.InvincibilityCounter = 0;
            native[0xd08b] = 66; native[0xd08d] = 99; native[0xd0a9] = 40;
            native.HitWithSword(7, 5);
            _inventory.GiveTreasure(TreasureId.BiggoronSword, 1); _inventory.EquipA(TreasureId.BiggoronSword);
            StepGameplayUpdates(3, Vector2.Zero, ["attack"], ["attack"], batched: batched);
            FailIf(hand.Health != 35 || native[0xd0a9] != 35 || _entities.Biggoron?.Weapon is null,
                $"Both original $35/$28 masks permit actual Biggoron damage: port={hand.Health}, ROM={native[0xd0a9]}, late={late}, batch={batched}.");
            _entities.ClearPhysicalPlayerItems(); _entities.Clear();
            StepGameplayUpdates(2, Vector2.Zero, batched: batched);
        }
        ReinitializeGameplayForValidation();
    }
}
