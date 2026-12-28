
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateFountainHeartPublicationRom()=>CompareFountainHeartAdmissionRom(publication:true);
    private void CompareFountainHeartAdmissionRom(bool publication=false)
    {
        foreach (bool batched in new[] { false, true })
        foreach (bool perturbTarget in publication?new[]{false,true}:new[]{false})
        foreach (var test in new (int Free, bool Release)[] { (0, false), (0, true), (1, false), (16,false) })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(2, 0xdf);
            _inventory.SetScriptedEquippedItems(0, 0); _inventory.ApplyDamage(4); _player.WarpTo(new(80, 112));
            FailIf(_collision.Collides(_player.Position), "Fairy capacity regression must approach over the actual room floor.");
            var fairy = _entities.Entities<FountainFairyRoomEntity>().Single();
            StepGameplayUpdates(60, Vector2.Zero, batched: batched);
            for (int step = 0; step < 20 && fairy.State == 3; step++) StepGameplayUpdates(1, Vector2.Up, batched: batched);
            FailIf(fairy.State != 4 || !_dialogue.IsOpen || !_player.CutsceneControlled || _collision.Collides(_player.Position),
                "Fairy healing must begin through the real reachable approach and dialogue.");
            _dialogue.Close();
            var native = F1Native(0x38, 0, 0, fairy.Position); F1Enemy(native); native[0xd084] = 4;
            F1Fill(test.Free, native);
            var observedCapture = new MovementScratchCapture(_runtimeState);int heartVisits=0;Vector2 cachedTarget=_player.Position;
            var angles=new System.Collections.Generic.HashSet<int>();
            if(publication)
            {
                var before=new PartMovementScratchProbe(()=>
                {
                    for(int i=0;i<4;i++)_runtimeState.SetWramByte(0xcec0+i,(byte)(0xa5+i));
                    cachedTarget=_player.EnemyContactPosition;
                    // declared later ENEMY writer: the already-sampled global
                    // target must survive a subsequent Link-coordinate write.
                    if(perturbTarget)_player.Position+=new Vector2(0,(_entities.FrameCounter&1)==0?1:-1);
                });
                _entities.EnemySlots.Bind(before,15);_entities.AddEntity(before);
                _entities.AddEntity(new PartMovementScratchProbe(observedCapture.Capture));
            }
            int elapsed = 0;
            void Compare()
            {
                elapsed++;
                if (native[0xd080] != 0) F1Enemy(native);
                Vector2 target=publication?cachedTarget:_player.Position;
                native[0xffb0] = (byte)target.Y; native[0xffb1] = (byte)target.X;
                native[0xcbe4] = (byte)_entities.ReadDisplayedHealth();
                // initialized filler slots are declared no-ops; retain their
                // occupancy during allocation, then suppress only their dispatch.
                var fillers = F1Parts.OccupiedSlots().Where(pair => pair.Entity is ItemPhaseValidationEntity).Select(pair => pair.Index).ToArray();
                foreach (int slot in fillers) native[0xd0c0 + slot * 256] = 0;
                if(publication)for(int i=0;i<4;i++)native[0xcec0+i]=(byte)(0xa5+i);
                native.AdvanceParts(_entities.FrameCounter);
                foreach (int slot in fillers) native[0xd0c0 + slot * 256] = 1;
                FailIf(fairy.HeartCount != native[0xd0b1] || _entities.Entities<FountainFairyHeartRoomEntity>().Count != F1Count(native, 0x30),
                    $"Fairy must count only admitted PART$30 hearts through completion, free={test.Free}, release={test.Release}, update={elapsed}.");
                if(publication)
                {
                    FailIf(observedCapture.Samples!=1||Enumerable.Range(0,4).Any(i=>observedCapture.Bytes[i]!=native[0xcec0+i]),
                        $"Fountain PART$30/free{test.Free}/release{test.Release}/update{elapsed}: original scaled circle scratch differs before interactions.");
                    foreach(var pair in F1Parts.OccupiedSlots().Where(p=>p.Entity is FountainFairyHeartRoomEntity))
                    {
                        var heart=(FountainFairyHeartRoomEntity)pair.Entity;int at=0xd0c0+pair.Index*256;
                        heartVisits++;angles.Add(heart.Angle);
                        FailIf(heart.Position!=new Vector2(native.Word(at+12)/256f,native.Word(at+10)/256f)||
                            heart.Angle!=native[at+9]||SomariaPrivate<int>(heart,"_counter")!=native[at+6],
                            $"Fountain PART$30/slot${pair.Index:x2}/update{elapsed}/perturb{perturbTarget}: native target, high/low coordinates or angle counter differs: XY{heart.Position}/{native.Word(at+12)/256f},{native.Word(at+10)/256f}, target{target}, currentLink{_player.Position}, angle{heart.Angle}/{native[at+9]}.");
                    }
                    observedCapture.Samples=0;
                }
            }
            StepGameplayUpdates(15, Vector2.Zero, batched: batched, afterUpdate: Compare);
            if (test.Release)
            {
                _entities.RetireEntity(_entities.PartSlots.Resolve(0)!);
                for (int i = 0; i < 64; i++) native[0xd0c0 + i] = 0;
            }
            StepGameplayUpdates(360, Vector2.Zero, batched: batched, afterUpdate: Compare);
            FailIf(fairy.HeartCount != 0 || _player.CutsceneControlled || native[0xd080] != 0,
                $"Fairy allocation completion: free={test.Free}, release={test.Release}, runtime={fairy.State}/{fairy.HeartCount}/control={_player.CutsceneControlled}, native={native[0xd080]}/{native[0xd084]}/{native[0xd0b1]}.");
            if(publication&&(test.Free>0||test.Release))FailIf(heartVisits<96||angles.Count!=32,
                "Admitted fountain hearts must exercise a complete original32-angle revolution before completion.");
            _entities.Clear();
        }
    }
}
