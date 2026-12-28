using System.Reflection;

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateOctogonCombatRom()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        foreach (bool batched in new[] { false,true })
        foreach (int room in new[] { 0x36,0x2d })
        foreach (bool contactProbe in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            _inventory.GiveTreasure(TreasureId.Flippers,0);
            _inventory.GiveTreasure(TreasureId.MermaidSuit,0);
            // declared encounter handoff: graphics resident, body alive in
            // this layer. Native state-zero initialization still allocates
            // and updates its shell through the actual object walk.
            byte[] shared = [1,(byte)(room == 0x36 ? 0 : 1),0xff,0x28,0x28,0x78,0xff,0];
            for (int index = 0; index < shared.Length; index++) _runtimeState.SetWramByte(0xcfd0+index,shared[index]);
            LoadValidationRoom(5,room); _inventory.EquipA(0); _inventory.EquipB(0);
            _player.WarpTo(new(0x78,0x98));
            FailIf(_collision.Collides(_player.Position),$"Octogon room$5:${room:x2} fixture must start on reachable lower floor.");
            var main = _entities.Entities<OctogonCharacter>().Single();
            var active = SomariaPrivate<List<IRoomEntity>>(_entities,"_activeEntities");
            var free = typeof(RoomEntityManager).GetMethod("FreeEntity",flags)!;
            foreach (var entity in active.Where(entity => entity.PresentationNode != main).ToArray())
            { active.Remove(entity); free.Invoke(_entities,[entity]); }
            var slots = _entities.EnemySlots;
            var parts = _entities.PartSlots;
            typeof(Player).GetField("_enemyInvincibilityFrames",flags)!.SetValue(_player,100000f);
            var rom = new EnemyStatusRom(_currentRoom,_saveData,_random.Calls);
            rom[0xcc08] = 0xc8; rom[0xcc0a] = 0xc9; rom[0xcc0c] = 0xca;
            rom[0xcc0e] = 0x8e; rom[0xcc10] = 0xa5;
            rom[0xcc12] = 0x8f; rom[0xcc14] = 0xa7;
            rom[0xcc39] = 0x0c; // both boss layers belong to present Mermaid's Cave.
            for (int index = 0; index < shared.Length; index++) rom[0xcfd0+index] = shared[index];
            int p0 = 0xd080+slots.OccupiedSlots().Single().Index*256;
            rom[p0] = 1; rom[p0+1] = 0x7d; rom[p0+2] = (byte)main.Record.SubId;
            rom[p0+11] = (byte)main.Position.Y; rom[p0+13] = (byte)main.Position.X;
            var seed = _random.CaptureState(); rom[0xff94] = seed.Rng1; rom[0xff95] = seed.Rng2;
            int update = 0;
            bool changedLayer = false;
            var emitted = new HashSet<int>();
            var checkedTextures = new HashSet<(ulong, int)>();
            var checkedOamTextures = new HashSet<(ulong, string, int)>();
            void Compare()
            {
                rom.Update(_entities.FrameCounter,_player.Position);
                foreach (var pair in slots.OccupiedSlots().Where(pair => pair.Entity.Node is OctogonCharacter))
                {
                    var actor = (OctogonCharacter)pair.Entity.Node; int p = 0xd080+pair.Index*256;
                    ValidateOctogonDrawTexture(actor,rom[p+0x1c]&7,checkedTextures);
                    if (!actor.ShellForm && actor.Visible)
                        ValidateOctogonOamTexture(actor,actor.CurrentDrawTexture,OctogonNativeOam(rom.Word(p+0x1e)),
                            rom[p+0x1d],rom[p+0x1c]&7,checkedOamTextures);
                    Vector2 xy = new(rom.Word(p+12)/256f,rom.Word(p+10)/256f);
                    FailIf(rom[p] == 0 || actor.State != rom[p+4] || actor.Depth != rom[p+3] ||
                        actor.Counter1 != rom[p+6] || actor.Counter2 != rom[p+7] || actor.Direction != rom[p+8] ||
                        actor.Angle != rom[p+9] || actor.Position != xy || (actor.ZFixed&0xffff) != rom.Word(p+14) ||
                        actor.Speed != rom[p+16] || actor.State != 0 && actor.Health != rom[p+41] ||
                        actor.CollisionType != rom[p+36] ||
                        (actor.InvincibilityCounter&255) != rom[p+43] || actor.TargetIndex != rom[p+48] ||
                        actor.SwimCounter != rom[p+53] || actor.AttackCounter != rom[p+54] ||
                        actor.Visible != ((rom[p+26]&128) != 0) || actor.AnimationParameter != rom[p+33],
                        $"Octogon room$5:${room:x2} slot${pair.Index:x2} update{update} batch={batched}: " +
                        $"runtime={actor.State:x2}/{actor.Depth}, c={actor.Counter1}/{actor.Counter2}, dir/angle={actor.Direction}/{actor.Angle}, XY={actor.Position}, Z={actor.ZFixed}, speed={actor.Speed}, HP={actor.Health}, target={actor.TargetIndex}, swim/attack={actor.SwimCounter}/{actor.AttackCounter}, anim={actor.AnimationParameter}, visible={actor.Visible}; " +
                        $"ROM={rom[p+4]:x2}/{rom[p+3]}, c={rom[p+6]}/{rom[p+7]}, dir/angle={rom[p+8]}/{rom[p+9]}, XY={xy}, Z={rom.Word(p+14)}, speed={rom[p+16]}, HP={rom[p+41]}, target={rom[p+48]}, swim/attack={rom[p+53]}/{rom[p+54]}, anim={rom[p+33]}, visible=${rom[p+26]:x2}; Link={_player.Position}, health={_inventory.HealthQuarters}, dying={_player.IsDying}, transition={IsTransitioning}, freeze={_entities.RoomEntityFreezeActive()}, text={_dialogue.IsOpen}, disabled={_entities.InitializedObjectsDisabledSource()}, palette={_entities.PaletteFadeActiveSource()}, frame={_entities.FrameCounter}.");
                }
                foreach (var pair in parts.OccupiedSlots().Where(pair => pair.Entity.Node is OctogonPart))
                {
                    var part = (OctogonPart)pair.Entity.Node; int p = 0xd0c0+pair.Index*256; emitted.Add(part.Id);
                    FailIf(rom[p] == 0 || part.State != rom[p+4] || part.Counter != rom[p+6] || part.Angle != rom[p+9] ||
                        part.Position != new Vector2(rom.Word(p+12)/256f,rom.Word(p+10)/256f) || (part.ZFixed&0xffff) != rom.Word(p+14) ||
                        part.Speed != rom[p+16] || part.SpeedZ != unchecked((short)rom.Word(p+0x14)) || part.Visible != ((rom[p+26]&128) != 0),
                        $"Octogon PART${part.Id:x2}:${part.SubId:x2} update{update}: runtime state={part.State}, c={part.Counter}, angle={part.Angle}, XY={part.Position}, Z={part.ZFixed}, speedZ={part.SpeedZ}, visible={part.Visible}; ROM={rom[p+4]}, c={rom[p+6]}, angle={rom[p+9]}, XY={rom.Word(p+12)/256f},{rom.Word(p+10)/256f}, Z={rom.Word(p+14)}, speedZ={unchecked((short)rom.Word(p+0x14))}, visible=${rom[p+26]:x2}.");
                }
                for (int index = 0; index < shared.Length; index++)
                    FailIf(_runtimeState.ReadWramByte(0xcfd0+index) != rom[0xcfd0+index],$"Octogon update{update}: shared byte${0xcfd0+index:x4} differs.");
                FailIf(RandomDiffers(seed, rom[0xff94], rom[0xff95], rom.RandomCalls),
                    $"Octogon update{update}: ordered global RNG differs, runtime={_random.CaptureState().Calls-seed.Calls}, ROM={rom.RandomCalls}.");
                changedLayer |= main.Depth != shared[1]; update++;
            }
            void Step(int count = 1) => StepGameplayUpdates(count,Vector2.Zero,batched:batched,afterUpdate:Compare);
            if (contactProbe)
            {
                // Body and shell both select COLLISIONEFFECT_DAMAGE_LINK_HIGH_KNOCKBACK.
                // Execute the actual scan from a collidable, initialized object at Link height.
                bool wantShell = room == 0x36;
                bool Ready(OctogonCharacter actor) => actor.ShellForm == wantShell && actor.CollisionEnabled &&
                    !actor.NativeHitPending && actor.InvincibilityCounter == 0 && Math.Abs(actor.ZFixed >> 8) < 7;
                for (int wait = 0; wait < 120 && !slots.OccupiedSlots().Any(pair =>
                    pair.Entity.Node is OctogonCharacter actor && Ready(actor)); wait++) Step();
                var contactSlot = slots.OccupiedSlots().FirstOrDefault(pair =>
                    pair.Entity.Node is OctogonCharacter actor && Ready(actor));
                FailIf(contactSlot.Entity is null, $"Octogon room${room:x2}: expected initialized collidable body/shell; " + string.Join(',',slots.OccupiedSlots().Select(pair => pair.Entity.Node is OctogonCharacter actor ? $"{actor.Record.SubId}:{actor.State}:{actor.Depth}:{actor.CollisionEnabled}:{actor.ZFixed}:{actor.InvincibilityCounter}" : "other")));
                var contactActor = (OctogonCharacter)contactSlot.Entity!.Node;
                int contactAddress = 0xd080 + contactSlot.Index*256;
                Vector2 linkPosition = contactActor.Position.Floor() + Vector2.Right;
                // Isolate only this collision target; preserve its native state/mode.
                for (int slot = 0; slot < 16; slot++)
                {
                    int enemy = 0xd080 + slot*256;
                    if (enemy != contactAddress) rom[enemy+0x24] = 0;
                    rom[0xd0c0+slot*256+0x24] = 0;
                }
                _player.WarpTo(linkPosition); _player.ClearInteractionKnockback(clearInvincibility:true);
                _entities.EnableLinkCollisionsAndMenu();
                rom[_runtimeState.FieldAddress("wDisableLinkCollisionsAndMenu")] = 0;
                rom[_runtimeState.FieldAddress("wMenuDisabled")] = 0;
                rom[0xd02a] = rom[0xd02b] = rom[0xd02d] = 0;
                rom[0xd004] = 1; rom[0xd024] = 0x80; rom[0xd029] = 1;
                rom[0xd026] = rom[0xd027] = 6;
                rom[0xd00b] = (byte)linkPosition.Y; rom[0xd00d] = (byte)linkPosition.X;
                rom.ResolveLinkCollisions();
                ((IPostObjectLinkContactRoomEntity)contactSlot.Entity).HandleLinkContact(_player);
                FailIf(rom[0xd02b] != 0x2a || rom[0xd02d] != 0x15 ||
                    _player.InvincibilityFrames != rom[0xd02b] || _player.KnockbackFrames != rom[0xd02d] ||
                    _player.PendingContactDamageRaw != (sbyte)rom[0xd025] || !_player.NativeContactSignal ||
                    contactActor.NativeHitPending != ((rom[contactAddress+0x2a]&0x80)!=0),
                    $"Octogon subid ${contactActor.Record.SubId:x2}: original body contact must use high recoil and invincibility.");
                continue;
            }
            if (room == 0x36) Step(1600);
            else
            {
                for (int cycle = 0; cycle < 10; cycle++)
                {
                    StepGameplayUpdates(80,Vector2.Left,["move_left"],["move_left"],batched,Compare);
                    StepGameplayUpdates(80,Vector2.Right,["move_right"],["move_right"],batched,Compare);
                }
                // native JUST_HIT accelerates the next phase after ten HP of
                // damage. Resolve the declared sword through its table scan;
                // the gameplay loop owns the following shell/phase handoff.
                var body = slots.OccupiedSlots().Single(pair => pair.Entity.Node == main);
                rom.HitWithSword(ItemCollisionType.L1Sword,10,body.Index);
                ((ILinkSwordStateAwareRoomEntity)body.Entity).SetLinkSwordState(SwordActionState.Swing,1);
                FailIf(!((ISwordHittableRoomEntity)body.Entity).ApplySwordHit(main.CollisionBounds,main.Position-Vector2.Right,10,
                    EnemyKnockbackStrength.Normal,new List<RoomEntitySpawn>()),"Underwater Octogon must accept the declared ten-HP contact.");
                Step(400);
            }
            FailIf(!changedLayer || !emitted.Contains(0x48),$"Octogon room$5:${room:x2} must complete its timed layer change and produce native depth charges: changed={changedLayer}, depth={main.Depth}, state=${main.State:x2}, phaseCounter={main.Counter2}, emitted={string.Join(',',emitted)}.");
            if (room == 0x2d) FailIf(!emitted.Contains(0x55),"Underwater Octogon must produce its trapping bubble.");
            else
            {
                // collisionEffect1b creates a clink but its LINKDMG_1c
                // does not write an attacker recoil counter.
                for (int wait = 0; wait < 400 && !slots.OccupiedSlots().Any(pair =>
                    pair.Entity.Node is OctogonCharacter { ShellForm: true, CollisionEnabled: true, InvincibilityCounter: 0 }); wait++)
                    Step();
                var shellSlot = slots.OccupiedSlots().FirstOrDefault(pair =>
                    pair.Entity.Node is OctogonCharacter { ShellForm: true, CollisionEnabled: true, InvincibilityCounter: 0 });
                FailIf(shellSlot.Entity is null, "The surface fixture must expose Octogon's collidable shell.");
                var shell = (OctogonCharacter)shellSlot.Entity!.Node;
                int address = 0xd080 + shellSlot.Index * 256;
                int collision = SwordCollision.Type(SwordActionState.Spin, 1);
                int initialHealth = shell.Health;
                rom.HitWithSword(collision, 4, shellSlot.Index);
                ((ILinkSwordStateAwareRoomEntity)shellSlot.Entity).SetLinkSwordState(SwordActionState.Spin, 1);
                var spawns = new List<RoomEntitySpawn>();
                bool accepted = ((ISwordHittableRoomEntity)shellSlot.Entity).ApplySwordHit(shell.CollisionBounds,
                    shell.Position - Vector2.Right, 4, EnemyKnockbackStrength.Normal, spawns);
                bool attackerRecoil = shellSlot.Entity is ISwordAttackerKnockbackRoomEntity recoil &&
                    recoil.TryGetSwordAttackerKnockback(EnemyKnockbackStrength.Normal, out var response) && response.Frames != 0;
                FailIf(!accepted || attackerRecoil || rom[0xd72d] != 0 ||
                    shell.Health != initialHealth || shell.Health != rom[address + 0x29] ||
                    !shell.NativeHitPending || (rom[address + 0x2a] & 0x80) == 0 ||
                    (shell.InvincibilityCounter & 0xff) != rom[address + 0x2b] ||
                    spawns.OfType<EnemyClinkSpawn>().Count() != 1,
                    "Octogon shell must deflect the spin sword with the native clink and no attacker recoil.");
            }

        }
        GD.Print("Validated executed clean-US Octogon body/shell initialization, visible sprite pixels and underwater palette, timed layer changes, attacks, fixed movement, shared handoff bytes and ordered native child/RNG updates through split/batched gameplay.");
    }

    private void ValidateOctogonDrawTexture(OctogonCharacter actor,int nativePalette,
        HashSet<(ulong, int)> checkedTextures)
    {
        if (actor.ShellForm || !actor.Visible) return;
        Texture2D texture = actor.CurrentDrawTexture;
        if (!checkedTextures.Add((texture.GetInstanceId(),nativePalette))) return;
        using Image image = texture.GetImage();
        int opaque = 0;
        // paletteData.s:paletteData4960, loaded into sprite palette$06 by
        // PALH_88; octogon.s:@subid1_1 selects it for the underwater body.
        Color[] underwaterColors = [new(0,0,0),new(25/31f,9/31f,1),new(27/31f,29/31f,1)];
        bool underwaterColor = false;
        for (int y = 0; y < image.GetHeight(); y++)
        for (int x = 0; x < image.GetWidth(); x++)
        {
            Color pixel = image.GetPixel(x,y);
            if (pixel.A < 0.1f) continue;
            opaque++;
            if (nativePalette != 6) continue;
            // Rgba8 quantization is at most half a byte per channel.
            bool Matches(Color color) => Math.Abs(pixel.R-color.R) < 1/255f &&
                Math.Abs(pixel.G-color.G) < 1/255f && Math.Abs(pixel.B-color.B) < 1/255f;
            FailIf(!underwaterColors.Any(Matches),
                $"ENEMY$7d:$01 animation${actor.AnimationIndex:x2}: pixel {pixel} differs from PALH_88/palette$06.");
            underwaterColor |= Matches(underwaterColors[1]) || Matches(underwaterColors[2]);
        }
        FailIf(opaque == 0 || nativePalette == 6 && !underwaterColor,
            $"ENEMY$7d:${actor.Record.SubId:x2} animation${actor.AnimationIndex:x2}: visible body must draw opaque pixels in native palette${nativePalette:x2}.");
    }
}
