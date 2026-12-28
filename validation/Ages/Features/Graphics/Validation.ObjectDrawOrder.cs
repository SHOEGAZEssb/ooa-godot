
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedExplicitNpcPriorityRom()
    {
        foreach(var game in new[]{OracleGame.Ages,OracleGame.Seasons})
        {
            bool ages=game==OracleGame.Ages;
            var native=new LinkCollisionRom(bankedStack:true,game:game);
            int activeType=ages?0xffae:0xffac;
            const int slot=0xdf40;
            native[activeType]=0x40;native[activeType+1]=0xdf;
            native[slot+0x0b]=98;native[0xd00b]=40;
            var npc=new NpcCharacter { Position=new Vector2(80,98) };
            try
            {
                native.Call(ages?0x1e45:0x1e03,bank:0,objectPage:0xdf,objectOffset:0x40);
                npc.SetExplicitDrawPriority(ObjectDrawPriority.BehindLinkZIndex,withTerrainEffects:true);
                FailIf(native[slot+0x1a]!=0xc2 || npc.NativeDrawFlags!=native[slot+0x1a],
                    $"{game}: a native explicit objectSetVisiblec2 must publish the behind-Link terrain-effect bucket.");
                native.Call(ages?0x22e0:0x229b,bank:0,objectPage:0xdf,objectOffset:0x40);
                npc.UpdateDrawPriority(new Vector2(80,40),withTerrainEffects:true);
                FailIf(native[slot+0x1a]!=0xc1 || npc.NativeDrawFlags!=native[slot+0x1a],
                    $"{game}: a later native relative-priority call must replace the explicit bucket.");
                native.Call(ages?0x1e72:0x1e30,bank:0,objectPage:0xdf,objectOffset:0x40);
                npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(native[slot+0x1a]));
                npc.UpdateNpc(1.0 / FixedUpdateClock.UpdatesPerSecond, new Vector2(80,40));
                FailIf(native[slot+0x1a]!=0x83 || npc.NativeDrawFlags!=native[slot+0x1a],
                    $"{game}: generic NPC presentation must preserve the native fixed visible83 byte, including bit 6.");
                native.Call(ages?0x1e7b:0x1e39,bank:0,objectPage:0xdf,objectOffset:0x40);
                npc.HideNativeSprite();
                FailIf(native[slot+0x1a]!=3 || npc.NativeDrawFlags!=native[slot+0x1a] || npc.Visible,
                    $"{game}: objectSetInvisible must clear only bit 7 and retain the original priority bucket.");
                npc.ClearNativeScrollVisibility();
                FailIf(npc.NativeDrawFlags!=0, $"{game}: scroll rejection must clear the full visible byte.");
            }
            finally{npc.Free();}
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var player = root._scene.Player;
                var memory = root._gameplaySession!.Rooms.RuntimeState;
                player.WarpTo(new(80, 40));
                var actor = new NpcCharacter { Position = new Vector2(80, 70) };
                try
                {
                    native[0xd00b] = 40;
                    native[0xd10b] = 64;
                    memory.SetWramByte(0xd10b, 64);
                    foreach (byte active in new byte[] { 0xd0, 0xd1 })
                    {
                        memory.SetField("wLinkObjectIndex", active);
                        native[ages ? 0xcc2c : 0xcc48] = active;
                        native[slot + 0x0b] = 70;
                        native.Call(ages ? 0x22e0 : 0x229b, bank: 0, objectPage: 0xdf, objectOffset: 0x40);
                        actor.UpdateDrawPriority(player, withTerrainEffects: true);
                        FailIf(native[slot + 0x1a] != (active == 0xd0 ? 0xc1 : 0xc2) ||
                            actor.NativeDrawFlags != native[slot + 0x1a] ||
                            ObjectDrawPriority.ToVisibleBucket(ObjectDrawPriority.RelativeToLink(70, player)) != (native[slot + 0x1a] & 3),
                            $"{game}: native priority must select active Link object {active:x2} rather than the rider sprite.");
                    }
                }
                finally
                {
                    memory.SetField("wLinkObjectIndex", 0xd0);
                    actor.Free();
                }
            });
        }
    }

    [Godot.IgnoreMember]
    private void ValidateObjectDrawOrder()
    {
        // bank0.s @getPriority: CP is unsigned and both Y operands are bytes.
        var npc = new NpcCharacter();
        foreach (var sample in new (float ObjectY, float LinkY, int Z, int Expected)[]
        {
            (51.75f, 40, 0, 9), (52, 40.75f, 0, 11),
            (11, 256, 0, 9), (12, 256, 0, 11),
            (0, 245, 0, 9), (1, 245, 0, 11),
            (200, 40, 1, 8), (200, 40, 16, 8),
            (200, 40, 17, 11), (200, 40, -1, 11)
        })
        {
            npc.Position = new Vector2(80, sample.ObjectY);
            npc.UpdateDrawPriority(new Vector2(80, sample.LinkY), sample.Z);
            FailIf(npc.ZIndex != sample.Expected, $"Native relative priority failed at Y={sample.ObjectY}/{sample.LinkY}, Z={sample.Z}.");
        }
        npc.SetFixedDrawPriority(ObjectDrawPriority.FixedHighPriorityZIndex);
        foreach (var sample in new (float ObjectY, float LinkY, int Z, int Expected)[]
        {
            (51.75f, 40, 0, 11), (52, 40.75f, 0, 12),
            (0, 245, 0, 11), (1, 245, 0, 12),
            (200, 40, 1, 9), (200, 40, 16, 9), (200, 40, 17, 12)
        })
            FailIf(ObjectDrawPriority.CompanionRelativeToLink(sample.ObjectY, sample.LinkY, sample.Z) != sample.Expected,
                $"Native companion priority failed at Y={sample.ObjectY}/{sample.LinkY}, Z={sample.Z}.");
        npc.UpdateDrawPriority(Vector2.Zero, 1);
        FailIf(npc.ZIndex != 12, "Fixed visible80 must bypass Link-relative priority.");
        npc.Free();

        LoadValidationRoom(3, 0xed);
        _player.WarpTo(new Vector2(80, 104));
        NpcCharacter syrup = _entities.Entities<NpcCharacter>().Single(n => n.Record.Id == 0x5f);
        NpcCharacter cucco = _entities.Entities<NpcCharacter>().Single(n => n.Record.Id == 0xc9);
        FailIf(cucco.ZIndex != 12 || syrup.ZIndex != 9,
            "3:ed requires cucco visible80 and Syrup's relative priority82.");

        var position = new Vector2(80, 80);
        FailIf(!_entities.TrySpawnEnemy(EnemyId.Octorok, 0, position, "Draw-order validation", out string error), error);
        OctorokCharacter first = _entities.Entities<OctorokCharacter>().Single();
        FailIf(!_entities.TrySpawnEnemy(EnemyId.Octorok, 0, position, "Draw-order validation", out error), error);
        OctorokCharacter second = _entities.Entities<OctorokCharacter>().Single(n => n != first);
        Node2D part = _entities.Spawn(new EnemyDeathPuffSpawn(position, DropsItem: false));
        Node2D item = _entities.Spawn(new BoomerangSpawn(position, 8));
        // queueDrawEverything: ITEM before ENEMY before PART before INTERACTION.
        // OAM's first object wins; Godot's last equal-Z sibling wins.
        FailIf(new[] { item, first, second, part, syrup }.Any(n => n.ZIndex != 9) ||
            !(item.GetIndex() > first.GetIndex() && first.GetIndex() > second.GetIndex() &&
              second.GetIndex() > part.GetIndex() && part.GetIndex() > syrup.GetIndex()),
            "Native ITEM/ENEMY/PART/INTERACTION precedence or ascending enemy slots changed.");

        NpcCharacter a = _entities.Spawn<NpcCharacter>(new CutsceneNpcSpawn(syrup.Record, "OrderA"));
        NpcCharacter b = _entities.Spawn<NpcCharacter>(new CutsceneNpcSpawn(syrup.Record, "OrderB"));
        int slot = _entities.InteractionSlot(a);
        FailIf(a.GetIndex() < b.GetIndex(), "Earlier interaction allocation must win equal-priority overlap.");
        a.SetActive(false);
        NpcCharacter reused = _entities.Spawn<NpcCharacter>(new CutsceneNpcSpawn(syrup.Record, "OrderReused"));
        FailIf(_entities.InteractionSlot(reused) != slot || reused.GetIndex() < b.GetIndex(),
            "Deleted event actor allocation must be reused with its original OAM precedence.");
        a.SetActive(true);
        FailIf(_entities.InteractionSlot(a) <= _entities.InteractionSlot(b) || a.GetIndex() > b.GetIndex(),
            "Reactivated event actor must acquire a live allocation and reorder its retained node.");

        LoadValidationRoom(3, 0xed);
        // breakTileDebris.s's soundAndPriorityTable, independent of factory data.
        foreach (var effect in new (RoomEntitySpawn Spawn, int Priority)[]
        {
            (new GrassDebrisSpawn(position), 8),
            (new ShovelDebrisSpawn(position, Vector2I.Down), 8),
            (new RockDebrisSpawn(position), 12),
            (new PuzzlePuffSpawn(position, SoundId.MusNone), 12),
            (new EnemyClinkSpawn(position), 12),
            (new EnemySplashSpawn(position, HazardType.Water), 8)
        })
            FailIf(_entities.Spawn(effect.Spawn).ZIndex != effect.Priority,
                $"{effect.Spawn.GetType().Name}: native effect table priority mismatch.");
        GD.Print("Validated native priority bytes, subpixel boundaries, byte wrap, positive Z, fixed priority, cross-pool order, ascending slots and event actor slot reuse.");
    }

    [Godot.IgnoreMember]
    private void ValidateItemDropDrawPriority()
    {
        foreach (bool batched in new[] { false, true })
        {
            LoadValidationRoom(3, 0xed);
            _player.WarpTo(new Vector2(32, 104));
            ItemDropEffect drop = _entities.Spawn<ItemDropEffect>(
                new ItemDropSpawn(ItemDropDatabase.Heart, new Vector2(80, 80)));
            StepGameplayUpdates(1, Vector2.Zero, batched: batched);
            FailIf(drop.ZIndex != 11 || drop.State != DropState.Bouncing,
                "PART_ITEM_DROP initialization must select visiblec1.");
            StepGameplayUpdates(90, Vector2.Zero, batched: batched);
            FailIf(drop.ZIndex != 8 || drop.State != DropState.Grounded,
                "PART_ITEM_DROP @doneBouncing must select visiblec3.");
            drop.AttachToItem(() => new ItemDropCarrier(0x06, new Vector2(80, 80), 0));
            StepGameplayUpdates(1, Vector2.Zero, batched: batched);
            FailIf(drop.ZIndex != 12 || drop.State != DropState.Attached,
                "PART_ITEM_DROP state3 must select visible80 when attaching to an item.");
        }
        GD.Print("Validated dropped-item visiblec1 -> visiblec3 -> visible80 through individual and batched gameplay updates.");
    }
}
