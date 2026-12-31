
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateRoomEventRetirement()
    {
        var failures = new List<string>();
        int cases = 0;
        foreach (bool batched in new[] { false, true })
        foreach (bool roomLoad in new[] { false, true })
        foreach (int updates in new[] { 3, 180 })
        {
            Check<HarpOfAgesEvent>(3, 0xae);
            Check<ImpaIntroEvent>(0, 0x6a);
            Check<NayruIntroEvent>(0, 0x39, () =>
            {
                _saveData.SetGlobalFlag(AgesGlobalFlag.PregameIntroDone);
                _saveData.SetGlobalFlag(GlobalFlag.IntroDone, false);
            });
            Check<PoeEvent>(0, 0x7c);
            Check<TokkeyEvent>(3, 0x8f);
            Check<TokayTheftEvent>(1, 0xaa);
            Check<GraveyardGhostKidsEvent>(0, 0x7b);
            Check<EnterPastEvent>(1, 0x39);
            Check<RaftwreckEvent>(1, 0xa8);
            Check<RalphAfterRaftonEvent>(1, 0x97, () => _saveData.SetGlobalFlag(0x15));
            Check<PreBlackTowerEvent>(1, 0x75, () => _inventory.GiveTreasure(TreasureId.MakuSeed, 0));
            Check<PostD3RemoteMakuEvent>(0, 0xba, () => _inventory.GiveTreasure(TreasureId.Essence, 2));
            Check<TokayCookEvent>(2, 0x3f);

            void Check<T>(int group, int room, Action? arrange = null) where T : class, IRoomEvent
            {
                cases++;
                ReinitializeGameplayForValidation();
                arrange?.Invoke();
                // the gathering event now starts on the placed $6b controller's
                // first object visit rather than during room construction.
                if (typeof(T) == typeof(NayruIntroEvent)) LoadNayruIntroValidationRoom();
                else LoadValidationRoom(group, room);
                IRoomEvent owner = _roomEvents.Get<T>();
                try
                {
                    // The native actor-owned events now reserve placements in
                    // state zero, then start during the actual interaction pass.
                    if (owner is HarpOfAgesEvent)
                    {
                        FailIf(owner.HasState || !_entities.EntityAdapters<HarpOfAgesSpawnerRoomEntity>().Any(),
                            "The Harp spawner must wait for its first physical interaction visit.");
                        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
                    }
                    if (owner is RalphAfterRaftonEvent)
                    {
                        FailIf(owner.HasState || !_entities.EntityAdapters<RalphAfterRaftonRoomEntity>().Any(actor => actor.NativeInitializationPending),
                            "Ralph must retain his uninitialized physical interaction before acquiring control.");
                        _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
                    }
                    if (owner is TokayTheftEvent)
                    {
                        FailIf(owner.HasState || _entities.EntityAdapters<NativeEventScriptNpcRoomEntity>()
                            .Count(actor => actor.NativeInitializationPending && actor.Npc.Record is { Id: 0x48, SubId: < 5 }) != 5,
                            "Tokay theft must reserve five physical state-zero actors.");
                        _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
                    }
                    if (owner is RaftwreckEvent wreck)
                    {
                        FailIf(wreck.HasState || !_entities.EntityAdapters<NativeEventScriptNpcRoomEntity>()
                            .Any(actor => actor.NativeInitializationPending && actor.Npc.Record.Id == AgesInteractionId.RaftwreckCutscene),
                            "Raftwreck must have an allocated, unstarted physical controller.");
                        VisitRaftwreckControllerForValidation();
                    }
                    if (owner is PostD3RemoteMakuEvent)
                    {
                        FailIf(owner.HasState || !_entities.EntityAdapters<NativeEventScriptNpcRoomEntity>()
                            .Any(actor => actor.NativeInitializationPending && actor.Npc.Record is { Id: 0x6b, SubId: 6 }),
                            "The post-D3 controller must reserve its state-zero physical slot.");
                        _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
                    }
                    if (owner is PoeEvent or GraveyardGhostKidsEvent)
                    {
                        var pending = _entities.EntityAdapters<NativeEventScriptNpcRoomEntity>()
                            .Where(actor => actor.NativeInitializationPending &&
                                actor.Npc.Record is { Id: 0x59 } or { Id: 0x3c, SubId: 3 or 4 } or { Id: 0x3f, SubId: 2 }).ToArray();
                        FailIf(pending.Length != (owner is PoeEvent ? 2 : 3) || owner.HasState ||
                            pending.Any(actor => actor.Npc.Visible),
                            "Debug room parsing must reserve the native actors before their initial visit.");
                        _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
                    }
                    FailIf(!owner.HasState, $"{typeof(T).Name} did not start in ${group:x}:${room:x2}.");
                    StepGameplayUpdates(updates, Vector2.Zero, batched: batched);
                    // room replacement retires nodes before event cancellation.
                    // Force the engine deletion boundary that synchronous tests
                    // otherwise omit, so retained hosts see disposed wrappers.
                    _entities.Clear();
                    DrainRetiredValidationNodes();
                    if (roomLoad) LoadValidationRoom(0, 0x66);
                    else owner.Cancel();
                    owner.Cancel();
                    FailIf(owner.HasState || owner.BlocksGameplay || owner.MenusDisabled || _player.CutsceneControlled,
                        $"{typeof(T).Name} retained state/control after cancellation.");

                    // a cancelled owner must also leave the next real tile warp
                    // usable. Approach $0:$66's house at tile $54 from below.
                    if (!roomLoad) LoadValidationRoom(0, 0x66);
                    _player.WarpTo(new(0x48, 0x68));
                    StepGameplayUpdates(24, Vector2.Up, batched: batched);
                    StepGameplayUpdates(160, Vector2.Zero, batched: batched);
                    FailIf(_activeGroup != 2 || _currentRoom.Id != 0xe7 || _transitions.IsTransitioning ||
                        _roomEvents.MenusDisabled || _entities.RuntimeState.ReadWramByte(AgesWramAddress.wDisabledObjects) != 0,
                        $"{typeof(T).Name} cancellation prevented $0:$66 -> $2:$e7 house arrival.");
                    Vector2 arrival = _player.Position;
                    StepGameplayUpdates(8, Vector2.Up, batched: batched);
                    FailIf(_player.Position == arrival,
                        $"{typeof(T).Name} cancellation left Link immobile in $2:$e7.");
                }
                catch (Exception exception)
                {
                    failures.Add($"{typeof(T).Name} ${group:x}:${room:x2} updates={updates}, batched={batched}, roomLoad={roomLoad}: {exception}");
                }
            }
        }
        FailIf(failures.Count != 0, string.Join("\n", failures));
        FailIf(cases != 104, $"Room-event retirement matrix expected 104 cases, got {cases}.");
        GD.Print("Validated 104 room-event retirement cases across 13 owners: direct/room-load cancellation, repeated cleanup, individual/batched updates and subsequent house warps.");
    }
}
