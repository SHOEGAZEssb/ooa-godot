
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateGhostChildrenScriptsRom()
    {
        ReinitializeGameplayForValidation();
        _saveData.SetRoomFlag(0, 0x7b, 0x40, false);
        LoadValidationRoom(0, 0x7b);
        var owner = _roomEvents.Get<GraveyardGhostKidsEvent>();
        var entities = _entities.EntityAdapters<NativeEventScriptNpcRoomEntity>()
            .Where(actor => actor.Npc.Record is { Id: 0x3c, SubId: 3 or 4 } or { Id: 0x3f, SubId: 2 }).ToArray();
        FailIf(entities.Length != 3 || entities.Any(actor => !actor.NativeInitializationPending),
            "Native child initialization fixture needs the three pending slots.");
        foreach (var other in _entities.EntityAdapters<IRoomEntity>().Where(entity => !entities.Any(actor => ReferenceEquals(actor, entity))).ToArray())
            _entities.RetireEntity(other);
        int[] slots = entities.Select(entity => _entities.InteractionSlot(entity.Npc)).ToArray();
        int[] addresses = slots.Select(slot => 0xd040 + slot * 256).ToArray();
        _player.WarpTo(new(40, 112));
        // This fixture isolates interactions after Link has already entered state01.
        _player.InitializeStandingWarpAnimation();
        var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0, 40, 112);
        for (int i = 0; i < entities.Length; i++)
        {
            int at = addresses[i];
            var npc = entities[i].Npc;
            native[at] = 1; native[at + 1] = (byte)npc.Record.Id; native[at + 2] = (byte)npc.Record.SubId;
            native[at + 11] = (byte)npc.Position.Y; native[at + 13] = (byte)npc.Position.X;
        }
        int textHold = 0, textCount = 0, rngBefore = _entities.RandomCalls;
        for (int visit = 0; visit < 900; visit++)
        {
            native.AdvanceInteractions(visit);
            _entities.UpdateNativeInteractionPass(_player, visit, lcdDisabled: true);
            for (int i = 0; i < entities.Length; i++)
            {
                int at = addresses[i];
                var actor = entities[i]; var npc = actor.Npc;
                bool live = native[at] != 0;
                FailIf((_entities.InteractionSlots.Resolve(slots[i]) is not null) != live || npc.Active != live,
                    $"Child {i}, visit {visit}: physical allocation differs.");
                if (!live) continue;
                foreach (int field in new[] {0x04,0x05,0x06,0x07,0x09,0x10,0x3d,0x38,0x39})
                    FailIf(actor.ReadByte(0x40 + field) != native[at + field],
                        $"Child {i}, visit {visit}, byte {field:x2}: clone {actor.ReadByte(0x40+field):x2}, ROM {native[at+field]:x2}.");
                FailIf(npc.Position != new Vector2(native.Word(at+12)/256f,native.Word(at+10)/256f) ||
                    npc.NativeState!.Word(0x4e) != native.Word(at+14) ||
                    npc.NativeState!.Word(0x54) != native.Word(at+20) ||
                    npc.NativeDrawFlags != native[at+0x1a] ||
                    npc.CurrentAnimationCounter != native[at+0x20] || npc.CurrentAnimationParameter != native[at+0x21],
                    $"Child {i}, visit {visit}: pose/Z/speedZ/animation differs. " +
                    $"XY {npc.Position}/{native.Word(at+12)/256f},{native.Word(at+10)/256f}, " +
                    $"Z {npc.NativeState!.Word(0x4e):x4}/{native.Word(at+14):x4}, " +
                    $"speedZ {npc.NativeState!.Word(0x54):x4}/{native.Word(at+20):x4}, " +
                    $"draw {npc.NativeDrawFlags}/{native[at+0x1a]}, " +
                    $"anim {npc.CurrentAnimationCounter}/{native[at+0x20]} param {npc.CurrentAnimationParameter}/{native[at+0x21]}.");
            }
            FailIf(owner.Signal != native[0xcfd1] || owner.Completed != ((native[0xc77b]&0x40)!=0) ||
                _runtimeState.ReadWramByte(AgesWramAddress.wDisabledObjects) != native[0xcc8a] ||
                _runtimeState.ReadWramByte(AgesWramAddress.wMenuDisabled) != native[0xcc02] ||
                _entities.RandomCalls-rngBefore != native.RandomCalls,
                $"Child visit {visit}: shared signal, flags, controls or RNG calls differ.");
            if (_player.CutsceneControlled)
            {
                var physical = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["special"][0];
                foreach (var (field, offset) in new (string, int)[] { ("id", 1), ("subid", 2), ("state", 4), ("substate", 5) })
                    FailIf(!physical.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[0xd000+offset],
                        $"Child visit {visit}: frozen normal Link {field} differs.");
            }
            FailIf(_dialogue.IsOpen != (native[0xcba0]!=0),
                $"Child visit {visit}: text gate differs.");
            if (_dialogue.IsOpen)
            {
                int text = ((native[0xcba3]-4)<<8) | native[0xcba2];
                FailIf(_dialogue.SourceTextId != text, $"Child visit {visit}: native text {text:x4}, clone {_dialogue.SourceTextId:x4}.");
                if (++textHold == 4)
                {
                    textCount++;
                    textHold=0; _dialogue.Close(); native[0xcba0]=0;
                }
            }
            if (addresses.All(at => native[at]==0)) break;
        }
        FailIf(owner.HasState || !owner.Completed || textCount != 5 || _player.CutsceneControlled,
            "The original three child scripts must finish, show five texts and restore control.");
    }

    [Godot.IgnoreMember]
    private void ValidateGhostChildrenFleeRom()
    {
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); _saveData.SetRoomFlag(0, 0x7b, 0x40, false); LoadValidationRoom(0, 0x7b);
            var owner = _roomEvents.Get<GraveyardGhostKidsEvent>();
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
            var lanes = Enum.GetValues<ChildRole>().Select(owner.Child).ToArray();
            foreach (var entity in _entities.EntityAdapters<IRoomEntity>().Where(entity => !lanes.Any(lane => ReferenceEquals(lane.Entity.Npc, entity.Node))).ToArray())
                _entities.RetireEntity(entity);
            _player.WarpTo(new(40, 112)); _player.BeginCutsceneControl(owner: owner);
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects, 1); _runtimeState.SetWramByte(AgesWramAddress.wMenuDisabled, 1);
            // isolate actor publication from cutscene01's later warp-query
            // writer using the same real source gate in both engines.
            _runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled, 1);
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0, 40, 112) { CompanionDispatchEnabled = true };
            native.InitializeLinkGameplay(); native[0xcc8a] = native[0xcc02] = 1;
            native[0xcc6e] = 1; // wWarpsDisabled, distinct from wDisableWarps/$ccb2.
            int[] addresses = lanes.Select(lane => 0xd040 + _entities.InteractionSlot(lane.Entity.Npc) * 256).ToArray();
            for (int i = 0; i < lanes.Length; i++)
            {
                int at = addresses[i]; native[at] = 1; native[at + 1] = (byte)lanes[i].Entity.Npc.Record.Id;
                native[at + 2] = (byte)lanes[i].Entity.Npc.Record.SubId;
                native[at + 11] = (byte)lanes[i].Entity.Npc.Position.Y; native[at + 13] = (byte)lanes[i].Entity.Npc.Position.X;
            }
            native.AdvanceInteractions(); // real graphics/script initialization, before declared flee setup.
            for (int i = 0; i < lanes.Length; i++)
            {
                var lane = lanes[i]; int at = addresses[i];
                var actor = lane.Entity;
                // Resume at the original scriptend with an active native movement
                // counter, exactly as the source interaction handles a moveright.
                var runner = new FearfulChildScriptHost(owner.Context, actor).CreateRunner();
                lane.Runner = runner;
                var commands = owner.Database.Commands(lane.Role);
                runner.Start(commands, commands.Count - 1);
                actor.WriteByte(0x45, i == 0 ? 0 : 2);
                actor.WriteByte(0x46, 0); actor.WriteByte(0x47, 0x38);
                actor.WriteByte(0x49, 8); actor.WriteByte(0x50, 0x50); actor.WriteByte(0x79, 0);
                actor.Npc.Position += new Vector2(0.25f, 0.5f);
                actor.Npc.SetScriptAnimation(actor.Npc.Record.RightAnimation);
                native[at + 4] = 1; native[at + 5] = i == 0 ? (byte)0 : (byte)2;
                native[at + 6] = 0; native[at + 7] = 0x38; native[at + 9] = 8; native[at + 0x10] = 0x50; native[at + 0x39] = 0;
                native.Word(at + 10, (int)(lane.Entity.Npc.Position.Y * 256)); native.Word(at + 12, (int)(lane.Entity.Npc.Position.X * 256));
                native[0xffae] = 0x40;
                byte[] wrapper = [0x16, (byte)(at >> 8), 0x3e, 1, 0xcd, 0x0a, 0x2b, 0xc9];
                for (int j = 0; j < wrapper.Length; j++) native[0xc100 + j] = wrapper[j];
                SomariaPrivate<FrontendRom>(native, "_rom").Call(0xc100, 0);
            }
            native[0xffae] = 0;
            int update = 0, moving = 0; bool completed = false;
            int[] exits = new int[3]; byte[] expected = new byte[4];
            void Seed() { for (int i = 0; i < 4; i++) { byte value = (byte)(0xa5 + i); native[0xcec0 + i] = value; _runtimeState.SetWramByte(0xcec0 + i, value); } }
            void Step(int count, bool text = false) => StepGameplayUpdates(count, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                bool[] live = addresses.Select(at => native[at] != 0).ToArray();
                native.UpdateGameplay(0, 0, 0xff, _entities.FrameCounter); update++;
                native.CheckTileWarps(); // source wWarpsDisabled gate preserves actor scratch.
                for (int i = 0; i < 4; i++) expected[i] = native[0xcec0 + i];
                for (int i = 0; i < lanes.Length; i++)
                {
                    int at = addresses[i]; bool alive = native[at] != 0;
                    if (live[i] && !text) moving++;
                    if (live[i] && !alive) exits[i] = update;
                    FailIf(lanes[i].Entity.Npc.Active != alive || alive &&
                        (lanes[i].Entity.ReadByte(0x47) != native[at + 7] || lanes[i].Entity.Npc.Position != new Vector2(native.Word(at + 12) / 256f, native.Word(at + 10) / 256f)),
                        $"Ghost child{i} visit{update}: source position/counter/screen-boundary deletion differs.");
                }
                completed = (native[0xc77b] & 0x40) != 0;
                FailIf(owner.Completed != completed || _runtimeState.ReadWramByte(AgesWramAddress.wDisabledObjects) != native[0xcc8a] ||
                    _runtimeState.ReadWramByte(AgesWramAddress.wMenuDisabled) != native[0xcc02] ||
                    _player.CutsceneControlled == completed || Enumerable.Range(0, 4).Any(i => _runtimeState.ReadWramByte(0xcec0 + i) != expected[i]),
                    $"Ghost escape visit{update}: flag={owner.Completed}/{completed}, controls={_player.CutsceneControlled}, mask={_runtimeState.ReadWramByte(AgesWramAddress.wDisabledObjects):x2}/{native[0xcc8a]:x2}, menu={_runtimeState.ReadWramByte(AgesWramAddress.wMenuDisabled):x2}/{native[0xcc02]:x2}, scratch=[{string.Join(',', Enumerable.Range(0,4).Select(i => _runtimeState.ReadWramByte(0xcec0+i)))}]/[{string.Join(',', expected)}].");
                Seed();
            });
            Seed(); Step(4); _dialogue.ShowMessage("Ghost escape hold.", _player.Position.Y); native[0xcba0] = 1;
            Step(3, true); _dialogue.Close(); native[0xcba0] = 0;
            Step(48); Step(2);
            FailIf(owner.HasState || !completed || moving < 100 || exits.Any(exit => exit == 0) || !(exits[1] < exits[2] && exits[2] < exits[0]),
                "Ghost children must leave independently in green/blue/red order, with first-exit control release.");
            LoadValidationRoom(0, 0x7b); StepGameplayUpdates(2, Vector2.Zero, batched: batched);
            FailIf(owner.HasState || lanes.Any(lane => lane.Entity.Npc.Active), "Completed ghost scene must remain suppressed on re-entry.");
        }
    }
}
