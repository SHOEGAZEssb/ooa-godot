namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateNativeCategories()
    {
        var contract = typeof(IRoomEntity).GetProperty(nameof(IRoomEntity.NativePool))!.GetMethod!;
        foreach (var type in typeof(IRoomEntity).Assembly.GetTypes().Where(type =>
            type.IsClass && !type.ContainsGenericParameters && typeof(IRoomEntity).IsAssignableFrom(type)))
        {
            // a subclass property must not silently leave an inherited interface default in use.
            if (type.GetProperty(nameof(IRoomEntity.NativePool))?.GetMethod is not { } getter) continue;
            var mapping = type.GetInterfaceMap(typeof(IRoomEntity));
            int index = Array.IndexOf(mapping.InterfaceMethods, contract);
            FailIf(index < 0 || mapping.TargetMethods[index] != getter,
                $"{type.Name}: the native category declaration must be the getter used through IRoomEntity.");
        }
        foreach (bool batched in new[] { false, true })
        {
            LoadValidationRoom(0, 0x60); _entities.Clear();
            _player.BeginCutsceneControl();
            var trace = new List<string>();
            var puff = new StationaryDebrisEffect();
            puff.Initialize(AgesGameContent.AssetRoot, new(80, 64), SoundId.MusNone);
            var logical = new NativeCategoryProbe(NativeObjectPool.None, () => trace.Add("L"), puff);
            var interaction = new NativeCategoryProbe(NativeObjectPool.Interaction, () => trace.Add("I"));
            var part = new NativeCategoryProbe(NativeObjectPool.Part, () => trace.Add("P"));
            var enemy = new NativeCategoryProbe(NativeObjectPool.Enemy, () => trace.Add("E"));
            var nativeEnemy = new EnemySlotLifetimeProbe();
            _entities.AddEntity(logical); _entities.AddEntity(interaction); _entities.AddEntity(part);
            _entities.AddEntity(nativeEnemy); _entities.AddEntity(enemy);
            FailIf(_entities.InteractionSlots.IndexOf(logical) != -1 ||
                _entities.InteractionSlots.RequireIndex(interaction) != 2 || _entities.PartSlots.RequireIndex(part) != 0 ||
                part.PartSlot != 0 || logical.PartSlot != -1 ||
                _entities.EnemySlots.IndexOf(nativeEnemy) != 0 || _entities.EnemySlots.IndexOf(enemy) != 1 ||
                _entities.RoomEnemyCount != 0,
                "Native declaration must allocate without a presenter or count capability; a PUFF presenter alone must not allocate an INTERACTION.");
            StepGameplayUpdates(1, Vector2.Zero, batched: batched);
            FailIf(string.Join(',', trace) != "E,P,I,L",
                "Declared native objects must run in ENEMY/PART/INTERACTION order before logical owners.");

            // a bound source page remains authoritative even for a logical observer.
            _entities.Clear(); trace.Clear();
            var bound = new NativeCategoryProbe(NativeObjectPool.None, () => trace.Add("B"));
            _entities.PartSlots.Bind(bound, 3);
            FailIf(bound.PartSlot != 3, "An explicitly allocated PART page must reach its owner before scene admission.");
            _entities.AddEntity(bound);
            _entities.AddEntity(new NativeCategoryProbe(NativeObjectPool.Interaction, () => trace.Add("I")));
            StepGameplayUpdates(1, Vector2.Zero, batched: batched);
            FailIf(string.Join(',', trace) != "B,I" || _entities.PartSlots.RequireIndex(bound) != 3,
                "Physical source membership must retain dispatch precedence over the ordinary allocation declaration.");

            _entities.Clear(); trace.Clear();
            bool firstWarpVisit = true;
            AddWarpProbe(5, () =>
            {
                trace.Add("parent");
                if (!firstWarpVisit) return;
                firstWarpVisit = false;
                AddWarpProbe(2, () => trace.Add("lower"));
                AddWarpProbe(6, () => trace.Add("higher"));
            });
            for (int visit = 0; visit < 2; visit++)
            {
                using var pass = _entities.RunTimeWarpSource(_player, interactionsDisabled: false, enemiesDisabled: true);
                FailIf(pass.MoveNext(), "Graphics-free category probes must not suspend the source pass.");
            }
            FailIf(string.Join(',', trace) != "parent,higher,lower,parent,higher",
                "cutscene1b updateAllObjects must visit a later INTERACTION birth now and a lower birth on the next pass.");

            void AddWarpProbe(int slot, Action update)
            {
                var probe = new NativeCategoryProbe(NativeObjectPool.Interaction, update);
                _entities.InteractionSlots.Bind(probe, slot);
                _entities.AddEntity(probe);
            }

            _entities.Clear();
            foreach (var (pool, capacity) in new[] {
                (NativeObjectPool.Enemy, 16), (NativeObjectPool.Part, 16), (NativeObjectPool.Interaction, 14) })
            {
                for (int index = 0; index < capacity; index++) _entities.AddEntity(new NativeCategoryProbe(pool));
                bool rejected = false;
                try { _entities.AddEntity(new NativeCategoryProbe(pool)); }
                catch (InvalidOperationException) { rejected = true; }
                FailIf(!rejected, $"Declared {pool} objects must reject an exhausted native pool.");
            }
            var observer = new NativeCategoryProbe(NativeObjectPool.None);
            _entities.AddEntity(observer);
            FailIf(_entities.EnemySlotAvailable || _entities.PartSlotAvailable || _entities.InteractionSlotAvailable ||
                _entities.EnemySlots.IndexOf(observer) >= 0 || _entities.PartSlots.IndexOf(observer) >= 0 ||
                _entities.InteractionSlots.IndexOf(observer) >= 0 || _entities.RoomEnemyCount != 0,
                "Logical owners must remain independent of exhausted native pools and room enemy counts.");
            _entities.Clear(); _player.EndCutsceneControl();
        }
    }
}
