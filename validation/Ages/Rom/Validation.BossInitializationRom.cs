
namespace Oracles;

public sealed partial class ValidationRoot
{
    // The native miniboss handlers publish both masks, not the
    // separate boss-death collision/menu gate.
    [Godot.IgnoreMember]
    private void ValidateMinibossIntroControlRom()
    {
        foreach (var (id, room) in new (int, int)[] { (0x70,0x18), (0x71,0x34), (0x72,0x4d), (0x73,0x80) })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(4,room);
            var owner = _entities.EntityAdapters<IRoomEntity>().Single(entity => id switch
            {
                0x70 => entity.PresentationNode is GiantGhiniBoss,
                0x71 => entity.PresentationNode is SwoopBoss,
                0x72 => entity.PresentationNode is SubterrorBoss,
                _ => entity.PresentationNode is ArmosWarriorActor
            });
            F1Retain(owner);
            _player.WarpTo(new(80,112));
            _runtimeState.SetField("wDisabledObjects",0); _runtimeState.SetField("wMenuDisabled",0);
            _runtimeState.SetField("wScrollMode",1); _runtimeState.SetField("wcc93",1);
            _entities.EnableLinkCollisionsAndMenu();
            if (owner.Node is EnemyCharacter boss) boss.Health=8;
            if (id != 0x73)
            {
                F1Set(owner.Node,"_initialized",true);
                F1Set(owner.Node,"_shuttersClosed",(Func<bool>)(() => false));
            }
            var native = F1Native(id,0,id==0x73?0:8,owner.Node.Position);
            native[0xcc8a]=native[0xcc02]=0; native[0xcd00]=1; native[0xcc93]=1;
            ((IFixedRoomEntity)owner).UpdateFrame(new(_player,_entities.FrameCounter,false,null),[]);
            F1Enemy(native);
            FailIf(native[0xcc8a] != 1 || native[0xcc02] != 1 ||
                _runtimeState.ReadField("wDisabledObjects") != native[0xcc8a] ||
                _runtimeState.ReadField("wMenuDisabled") != native[0xcc02] ||
                _entities.LinkCollisionsAndMenuDisabled,
                $"ENEMY ${id:x2}: intro must publish original Link and menu mask before other visits.");

            if (id == 0x70)
            {
                F1Set(owner.Node,"_state",GiantGhiniBossBossState.IntroFlicker);
                F1Set(owner.Node,"_counter",1); native[0xd085]=2; native[0xd086]=1;
            }
            else if (id == 0x72)
            {
                F1Set(owner.Node,"_substate",3); native[0xd085]=3; native[0xcba0]=0;
            }
            else { _entities.Clear(); continue; }

            ((IFixedRoomEntity)owner).UpdateFrame(new(_player,_entities.FrameCounter,false,null),[]);
            F1Enemy(native);
            FailIf(native[0xcc8a]!=0 || native[0xcc02]!=0 ||
                _runtimeState.ReadField("wDisabledObjects")!=native[0xcc8a] ||
                _runtimeState.ReadField("wMenuDisabled")!=native[0xcc02],
                $"ENEMY ${id:x2}: actual source completion must release both intro masks.");
            _entities.Clear();
        }
    }

    [Godot.IgnoreMember]
    private void ValidateBossInitializationRom()
    {
        foreach (bool batched in new[] { false, true })
        foreach (var source in new[] { (Id:0x79, Room:0x2b),(Id:0x71,Room:0x34),(Id:0x72,Room:0x4d),
            (Id:0x78,Room:0x13),(Id:0x7a,Room:0x4a) })
        foreach (bool fullParts in source.Id == 0x71 ? new[] { false,true } : new[] { false })
        {
            ReinitializeGameplayForValidation();
            _saveData.SetRoomFlag(4,source.Room,0x80,false); LoadValidationRoom(4,source.Room);
            var owner = _entities.EntityAdapters<IRoomEntity>().Single(entity => source.Id switch
            {
                0x79 => entity.PresentationNode is HeadThwompBoss, 0x71 => entity.PresentationNode is SwoopBoss,
                0x72 => entity.PresentationNode is SubterrorBoss, 0x78 => entity is MultipartBossSpawner,
                _ => entity.PresentationNode is ShadowHagBoss
            });
            F1Retain(owner);
            int slot = F8Enemies.IndexOf(owner);
            FailIf(slot != 0,
                $"ENEMY${source.Id:x2}: actual placement must bind its native enemy slot before initialization.");
            _inventory.SetScriptedEquippedItems(0,0);
            // declared clear floor and frozen state8 isolate the common state0
            // handoff; this is not a boss encounter or a room-approach proof.
            FillValidationRoom(0xa2,width:15,height:11);
            _player.WarpTo(new(16,160)); _player.Face(Vector2I.Down);
            _runtimeState.SetField("wScrollMode",8); _runtimeState.SetField("wScreenTransitionDirection",1);
            _runtimeState.SetField("wLinkForceState",0); _runtimeState.SetField("wPaletteThread_mode",0);
            _runtimeState.SetField("wDisabledObjects",0); _runtimeState.SetField("wcc93",0);
            _runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled,1);
            var native = F1Native(source.Id,0,0,owner.Node.Position);
            native.InitializeLinkGameplay(); native.InitializeLinkWalkingAnimation();
            native[0xd080]=0x11; native[0xd008]=2; native[0xd009]=0xff; native[0xd01a]=0xc1;
            native[AgesWramAddress.wWarpsDisabled]=1;
            foreach (string field in new[] { "wScrollMode","wScreenTransitionDirection","wLinkForceState",
                "wLinkStateParameter","wcc50","wcc52","wDisabledObjects","wcc93" })
                native[_runtimeState.FieldAddress(field)]=_runtimeState.ReadField(field);
            if (fullParts) F1Fill(0,native);
            var seed = _random.CaptureState(); var sounds = _sound.AttachPlayRequestAudit();
            _entities.DispatchScrollingObjects(_player); F1Enemy(native);
            string context=$"boss-init${source.Id:x2}/batch{batched}/fullParts{fullParts}";
            FailIf(native.RandomCalls != 1 || _random.CaptureState().Calls-seed.Calls != 1 ||
                _runtimeState.ReadField("wLinkForceState") != 0x0b || _runtimeState.ReadField("wLinkStateParameter") != 0x16 ||
                _player.FacingVector != Vector2I.Right || _player.PrecisePosition != new Vector2(16,160),
                context+": state0 must consume one native common RNG draw and publish its request before Link moves.");
            FailIf(!SomariaPrivate<bool>(owner.Node,"_initialized") || native[0xd084] != (source.Id == 0x78 ? 1 : 8),
                context+": source state0 must finish before scrolling presentation is exposed.");
            if (source.Id == 0x79)
                FailIf(!owner.Node.Visible || SomariaPrivate<int>(owner.Node,"_counter") != native[0xd086],
                    context+": Head Thwomp must publish its solid visible body and native counter18 in state0.");
            else FailIf(owner.Node.Visible,context+": native initial body/spawner must remain hidden.");
            if (source.Id == 0x72)
                FailIf(SomariaPrivate<int>(owner.Node,"_counter2") != native[0xd087],context+": Subterror must retain state0 counter2=30.");
            if (source.Id == 0x71)
                FailIf(_entities.Entities<BossShadowEffect>().Count != F1Count(native,7) || F1Count(native,7) != (fullParts ? 0 : 1),
                    context+": Swoop must attempt its one optional source state0 shadow before state8.");
            if (source.Id == 0x7a)
            {
                int request = _runtimeState.FieldAddress("wEnemyIDToLoadExtraGfx");
                FailIf(native[request] != 0x7a || _runtimeState.ReadWramByte(request) != native[request] ||
                    _entities.ObjectGraphics.PendingExtraGraphicsWaits() != 2,
                    context + ": state0 must publish the original two-header Shadow Hag/bug graphics chain.");
            }
            void Check()
            {
                foreach (string field in new[] { "wLinkForceState","wLinkStateParameter","wcc93","wDisableLinkCollisionsAndMenu" })
                    FailIf(_runtimeState.ReadField(field) != native[_runtimeState.FieldAddress(field)],context+$": {field} differs.");
                FailIf(_entities.NativeActiveMusicSource() != native[_runtimeState.FieldAddress("wActiveMusic")] ||
                    _player.PrecisePosition != new Vector2(native.Word(0xd00c)/256f,native.Word(0xd00a)/256f) ||
                    _player.NativeForcedMovementActive != (native[0xd004] == 0x0b),context+": native sound gate/Link handoff differs.");
                FailIf(RandomDiffers(seed,native[0xff94],native[0xff95],native.RandomCalls) ||
                    !sounds.Requests.SequenceEqual(native.Sounds),context+": ordered native RNG/cues differ.");
            }
            Check(); _entities.DispatchScrollingObjects(_player); Check(); // no replay while initialized bodies remain frozen.
            if (fullParts)
            {
                foreach (var part in F1Parts.OccupiedSlots().Select(slot => slot.Entity).ToArray()) _entities.RetireEntity(part);
                for (int index=0;index<16;index++) native[0xd0c0+index*256]=0;
            }
            _runtimeState.SetField("wScrollMode",1); native[_runtimeState.FieldAddress("wScrollMode")]=1;
            _runtimeState.SetField("wDisabledObjects",4); native[0xcc8a]=4; // native enemy-category gate; parts still update.
            native.HostileEnemiesEnabled=true; native.HostilePartsEnabled=true; native.NativeGameKeysEnabled=true;
            StepGameplayUpdates(4,Vector2.Zero,[],[],batched,afterUpdate: () =>
            { native.UpdateGameplay(0,0,0xff,_entities.FrameCounter); Check(); });
            FailIf(_player.PrecisePosition != new Vector2(19,160),context+": deferred request must consume, then move on three selected Link visits.");
            if (source.Id == 0x71 && fullParts)
                FailIf(_entities.Entities<BossShadowEffect>().Count != 0 || F1Count(native,7) != 0,
                    context+": released capacity must not replay Swoop's optional state0 shadow.");
        }
        ReinitializeGameplayForValidation();
        GD.Print("Compared five native boss initializers/preload, one common RNG draw, header/request ownership, Swoop shadow capacity and actual Link handoff in both schedules.");
    }
}
