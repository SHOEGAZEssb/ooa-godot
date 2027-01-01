using System.Reflection;

namespace Oracles;

public partial class ValidationRoot
{
    private sealed class PostOrderProbe(NativeObjectPool pool) : IRoomEntity
    {
        public NativeObjectPool NativePool => pool;
        public Node2D? PresentationNode => null;
        public void SetTransitionDrawOffset(Vector2 offset) { }
    }

    [Godot.IgnoreMember]
    private void ValidateDynamicItemSlots()
    {
        var pool=new DynamicItemSlotPool();
        object[] owners=[new(),new(),new(),new(),new()];
        bool[] live=[true,true,true,true,true];
        for(int i=0;i<5;i++)
        {
            int index=i;
            FailIf(pool.TryAllocate(owners[i],i==0||i==3?0x18:0x20,()=>live[index])!=0xd7+i,
                "getFreeItemSlot must allocate exactly the ascending $d7-$db pool.");
        }
        FailIf(pool.FindFree()!=-1 || pool.TryAllocate(new(),0x18,()=>true)!=-1 ||
            pool.FindItem(0x18)!=owners[0] || pool.FindItem(0x18,0xd7)!=owners[3],
            "Somaria must share a full five-slot pool and find old ITEM$18 in slot order.");
        // marking an old block for replacement is not itemDelete. The full
        // allocator must continue to fail until its later handler retires it.
        FailIf(pool.FindFree()!=-1,"An old-block lookup must not release its slot.");
        live[3]=false; live[1]=false;
        object replacement=new();
        FailIf(pool.TryAllocate(replacement,0x18,()=>true)!=0xd8 || pool.FindFree()!=0xda || pool.SlotOf(owners[1])!=-1,
            "Dynamic item allocation must reuse the lowest deleted slot before deferred scene cleanup.");
        pool.Clear(); FailIf(pool.FindFree()!=0xd7,"Room clear must reset dynamic slot ownership.");
        int liveId=0x24;
        var seedOwner=new object();
        FailIf(pool.TryAllocate(seedOwner,liveId,()=>true,currentId:()=>liveId)!=0xd7 ||
            pool.FindItem(0x24)!=seedOwner,"Mystery must initially publish ITEM24.");
        liveId=0x20;
        FailIf(pool.FindItem(0x24)!=null || pool.FindItem(0x20)!=seedOwner ||
            pool.InspectSlot(0xd7)?.Id!=0x20 || pool.SlotOf(seedOwner)!=0xd7 || pool.FreeCount!=4,
            "An in-place item ID change must retain its original slot and update native lookup.");
        pool.Clear();
        bool firstLive=true;
        object first=new(), later=new(), earlier=new();
        pool.TryAllocate(first,0x18,()=>firstLive);
        var visited=new System.Collections.Generic.List<object>();
        foreach(object owner in pool.LiveOwners())
        {
            visited.Add(owner);
            if(owner!=first) continue;
            pool.TryAllocate(later,0x20,()=>true);
            firstLive=false;
            pool.TryAllocate(earlier,0x21,()=>true);
        }
        FailIf(!visited.SequenceEqual(new[]{first,later}) || !pool.LiveOwners().SequenceEqual(new[]{earlier,later}),
            "updateItems must visit a newly allocated later slot now and an already visited replacement on the next pass.");

        // A retired presenter must not clear the successor's actual bytes.
        var memory = new OracleRuntimeState(OracleGame.Ages);
        var physical = new DynamicItemSlotPool(memory);
        bool originalLive = true;
        object original = new(), successor = new();
        int slot = physical.TryAllocate(original, ItemId.Bomb, () => originalLive);
        var oldWrite = physical.BindNativeEnabled(slot, original);
        oldWrite(0xff, 3);
        originalLive = false;
        int next = physical.TryAllocate(successor, ItemId.Bomb, () => true);
        var newWrite = physical.BindNativeEnabled(next, successor);
        newWrite(0xff, 3);
        oldWrite(0xff, 0);
        FailIf(next != slot || memory.ReadWramByte(slot << 8) != 3 ||
            !physical.NativeEnabledKnown(next, successor) || physical.NativeEnabledKnown(next, original),
            "Retired native ITEM owner cannot clear the reused enabled register.");
        newWrite(2, 0);
        FailIf(memory.ReadWramByte(next << 8) != 1, "The active owner must clear only its held bit.");
        physical.Clear();
        FailIf(memory.ReadWramByte(next << 8) != 0, "Room clear must retire the actual enabled register.");

        // The collision snapshot must preserve the previous stable ordering,
        // lookup order (including liveness side effects), and native bytes.
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            IRoomEntity[] actors = Enumerable.Range(0, 7).Select(_ => (IRoomEntity)new EnemySlotLifetimeProbe()).ToArray();
            List<IRoomEntity> scene = [actors[5], actors[3], actors[0], actors[4], actors[2], actors[6], actors[1], actors[0]];
            bool[] alive = [true, true, true, true];
            var oldMemory = new OracleRuntimeState(game);
            var newMemory = new OracleRuntimeState(game);
            List<int> oldChecks = [], newChecks = [];
            DynamicItemSlotPool Bind(OracleRuntimeState state, List<int> checks)
            {
                var slots = new DynamicItemSlotPool(state);
                for (int i = 0; i < alive.Length; i++)
                {
                    int index = i;
                    int page = slots.TryAllocate(actors[i], ItemId.Bomb,
                        () => { checks.Add(index); return alive[index]; }, 0xd7 + i);
                    slots.BindNativeEnabled(page, actors[i])(0xff, 1);
                }
                checks.Clear();
                return slots;
            }
            var previous = Bind(oldMemory, oldChecks);
            var current = Bind(newMemory, newChecks);
            alive[1] = false;
            IRoomEntity[] expected = scene.OrderBy(item =>
                previous.SlotOf(item) is int itemSlot && itemSlot >= 0 ? itemSlot : int.MaxValue).ToArray();
            using var ordered = new RoomEntitySnapshot(scene, current);
            FailIf(!ordered.Entities.ToArray().SequenceEqual(expected) || !newChecks.SequenceEqual(oldChecks) ||
                newMemory.ReadWramByte(0xd800) != oldMemory.ReadWramByte(0xd800) ||
                newMemory.ReadWramByte(0xd800) != 0,
                $"{game}: native collision order or stale-slot liveness publication differs from the original stable walk.");
            scene.Clear();
            FailIf(!ordered.Entities.ToArray().SequenceEqual(expected),
                $"{game}: the ordered collision snapshot must outlive a mutation of the live scene list.");
        }

        // A typed scan matches OfType<T>().ToArray() membership, including
        // repeated references, and a nested scan sees the new scene instead.
        var firstMatch = new EnemySlotLifetimeProbe();
        var secondMatch = new EnemySlotLifetimeProbe();
        var unrelated = new NativeCategoryProbe(NativeObjectPool.Part);
        List<IRoomEntity> typedScene = [firstMatch, unrelated, secondMatch, firstMatch];
        var expectedMatches = typedScene.OfType<EnemySlotLifetimeProbe>().ToArray();
        using (var typed = new RoomEntitySnapshot<EnemySlotLifetimeProbe>(typedScene))
        {
            typedScene.Clear();
            typedScene.Add(unrelated);
            using var empty = new RoomEntitySnapshot<EnemySlotLifetimeProbe>(typedScene);
            FailIf(empty.Entities.Length != 0 || !typed.Entities.ToArray().SequenceEqual(expectedMatches),
                "A pooled typed snapshot must preserve membership, duplicate ties and nested mutation isolation.");
        }

        // Post-object visitation preserves the original two-key stable sort, including duplicates,
        // unbound fallback phases, reused slots, and a scene larger than the stack key buffer.
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            var runtime = new OracleRuntimeState(game);
            var enemies = new EnemySlotPool(runtime);
            var parts = new PartSlotPool(runtime);
            var interactions = new InteractionSlotPool(() => 0);
            IRoomEntity[] actors = Enumerable.Range(0, 9).Select(i => (IRoomEntity)new PostOrderProbe((NativeObjectPool)(i % 4))).ToArray();
            enemies.Bind(actors[0], 15); enemies.Bind(actors[1], 0);
            parts.Bind(actors[2], 12); parts.Bind(actors[3], 0);
            interactions.RestoreOwner(actors[4], 2);
            List<IRoomEntity> scene = Enumerable.Range(0, 160).Select(i => actors[(i * 7) % actors.Length]).ToList();
            int Phase(IRoomEntity entity) => enemies.IndexOf(entity) >= 0 ? 0 : parts.IndexOf(entity) >= 0 ? 1 :
                interactions.IndexOf(entity) >= 0 ? 2 : entity.NativePool switch { NativeObjectPool.Enemy => 0, NativeObjectPool.Part => 1, _ => 2 };
            int Slot(IRoomEntity entity) => enemies.IndexOf(entity) is var enemy && enemy >= 0 ? enemy :
                parts.IndexOf(entity) is var part && part >= 0 ? part : 16;
            var expected = scene.OrderBy(Phase).ThenBy(Slot).ToArray();
            using var ordered = new RoomEntitySnapshot(scene, enemies, parts, interactions);
            FailIf(!ordered.Entities.ToArray().SequenceEqual(expected) || actors.Any(actor =>
                RoomEntitySnapshot.NativePhase(actor, enemies, parts, interactions) != Phase(actor)),
                $"{game}: native phase/slot order differs from the original stable sort.");
            scene.Clear();
            FailIf(!ordered.Entities.ToArray().SequenceEqual(expected), $"{game}: post-object snapshot changed after scene mutation.");
        }

        void Step(string? button=null) =>
            StepGameplayUpdates(1, Vector2.Zero, button is null?[]:[button], button is null?[]:[button], batched: true);
        var bombs=new BombEffect[5]; var record=BombDatabase.For(AgesGameContent.AssetRoot).Data;
        for(int i=0;i<5;i++) bombs[i]=_entities.Spawn<BombEffect>(new BombSpawn(_player,record,_rooms.ActiveGroup,_=>{}));
        FailIf(_entities.DynamicItemSlotAvailable || _entities.TrySpawnSwordBeam(_player.Position,0),
            "Live bombs must fill the shared item pool and block a sword-beam allocation.");
        _inventory.GiveTreasure(TreasureId.SwitchHook,1);
        _inventory.EquipA(TreasureId.SwitchHook);
        Step("attack"); Step();
        var hook=_entities.SwitchHook!.Item!;
        FailIf(hook.ChainAllocated || hook.ChainVisible,
            "Switch Hook's reserved weapon must remain usable while its dynamic chain allocation fails.");
        bombs[1].Discard();
        FailIf(!_entities.DynamicItemSlotAvailable,"itemDelete must release capacity before removal of the finished scene node.");
        Step();
        FailIf(!hook.ChainAllocated || !hook.ChainVisible || _entities.DynamicItemSlotAvailable,
            "Switch Hook must retry and occupy the newly released dynamic slot.");
        hook.Delete();
        FailIf(_entities.DynamicItemSlotAvailable,
            "Deleting the weapon before chain post must not release the chain's own item slot early.");
        hook.UpdatePost(_player.Position,false);
        FailIf(!_entities.DynamicItemSlotAvailable || hook.ChainAllocated,
            "Chain post must retire its slot after the related weapon disappears.");
        FailIf(!_entities.TrySpawnSwordBeam(_player.Position,0) || _entities.DynamicItemSlotAvailable,
            "The next sword beam must reuse the chain's released slot.");
        _entities.Clear();
        FailIf(!_entities.DynamicItemSlotAvailable,"Clearing live items must release shared allocation state.");
        var bomb=_entities.Spawn<BombEffect>(new BombSpawn(_player,record,_rooms.ActiveGroup,_=>{}));
        _entities.TrySpawnSwordBeam(_player.Position,0);
        var beam=(SwordBeamEffect)_entities.EntityAdapters<SwordBeamRoomEntity>().Single().Node;
        var textSource=_entities.TextActiveSource;
        try
        {
            _entities.TextActiveSource=()=>true;
            Step();
            FailIf(bomb.SetupPending || !beam.Initialized || bomb.ElapsedFrames!=1,
                "updateItems must initialize ITEM$03/$27 state0 even while text freezes initialized items.");
            Vector2 frozenBeam=beam.Position;
            Step();
            FailIf(bomb.ElapsedFrames!=1 || beam.Position!=frozenBeam,"Initialized ITEM$03/$27 must freeze during text.");
        }
        finally { _entities.TextActiveSource=textSource; }
        int observed=0;
        var observer=new ItemPhaseValidationEntity(()=>
        {
            observed++;
            FailIf(bomb.ElapsedFrames!=1+observed || !beam.Initialized,
                "The enemy pass must observe exactly one prior ITEM$03/$27 update, not a later interaction-phase update.");
        });
        _entities.EnemySlots.Bind(observer,0);
        _entities.AddEntity(observer);
        Step();
        Application.Capture([],[],Vector2.Zero);
        Application.Advance(2.0/60.0);
        FailIf(observed!=3 || bomb.ElapsedFrames!=4,"Dynamic items must advance once per gameplay update, including batched host frames.");
        _entities.Clear();
        GD.Print("Validated shared $d7-$db allocation and live slot traversal, bomb/beam item-before-enemy updates, state0 text eligibility, batched updates, and Switch Hook chain retry/post retirement.");
    }
}
