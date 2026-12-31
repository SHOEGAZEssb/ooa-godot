
namespace Oracles;

public sealed partial class ValidationRoot
{
    private void CompareLegacyBossDeathAdmissionRom()
    {
        foreach (var test in new (int Id, int Room, Type Type)[] { (0x70, 0x18, typeof(GiantGhiniBoss)),
            (0x71, 0x34, typeof(SwoopBoss)), (0x72, 0x4d, typeof(SubterrorBoss)),
            (0x78, 0x13, typeof(PumpkinHeadBoss)), (0x79, 0x2b, typeof(HeadThwompBoss)),
            (0x7a, 0x4a, typeof(ShadowHagBoss)) })
        foreach (bool batched in new[] { false, true })
        foreach (int free in new[] { 0, 1 })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(4, test.Room);
            _inventory.SetScriptedEquippedItems(0, 0); _player.WarpTo(new(16, 112)); _player.BeginCutsceneControl();
            IRoomEntity parent;
            Node2D boss;
            if (test.Id == 0x78)
            {
                // Pumpkin Head's physical ghost (subid 2), not the body,
                // owns enemyBoss_dead after the related actors retire.
                var spawner = _entities.EntityAdapters<MultipartBossSpawner>().Single();
                F1Retain(spawner);
                var frame = new RoomEntityFrame(_player, _entities.FrameCounter, false);
                spawner.UpdateFrame(frame, []); spawner.UpdateFrame(frame, []);
                _entities.RetireEntity(spawner);
                boss = _entities.EntityAdapters<PumpkinHeadBossRoomEntity>().Single().Node;
                parent = _entities.EntityAdapters<PumpkinHeadFollowerRoomEntity>().Single(f => f.SubId == 2);
                F1Set(boss, "_bodyRetired", true); F1Set(boss, "_headRetired", true);
                F1Set(boss, "_relatedDeathRequested", true);
                F1Set(boss, "_ghostPosition", new Vector2(80,72)); F1Set(boss, "_ghostZ", 0);
                F1Set(boss, "_ghostHealth", 0);
            }
            else
            {
                parent = _entities.EntityAdapters<IRoomEntity>().Single(actor => actor.PresentationNode?.GetType() == test.Type);
                boss = parent.Node;
            }
            F1Retain(parent);
            boss.Position = new(80, 72);
            test.Type.GetField("_initialized", F1Hidden)?.SetValue(boss, true);
            parent.GetType().GetField("_initialized", F1Hidden)?.SetValue(parent, true);
            if (boss is PumpkinHeadBoss)
            {
                F1Set(boss, "_state", BossState.Dying);
                F1Set(boss, "_ghostDeathStarted", true);
                F1Set(boss, "_ghostDeathCounter", 2);
            }
            else
            {
                F1Set(boss, "_dying", true); F1Set(boss, "_deathCounter", 2);
                ((EnemyCharacter)boss).Health = boss is GiantGhiniBoss or SwoopBoss ? 0 : 1;
            }
            var native = F1Native(test.Id, test.Id == 0x78 ? 2 : 0, 8, boss.Position);
            native[0xd0a9] = 0; native[0xd0a4] = 0; native[0xd086] = 2;
            F1Fill(free, native);
            // commonBossCode.s is included in both original boss banks. Execute the
            // shared terminal allocator directly; each runtime species reaches
            // it through its real application update, not a whole boss fight.
            var bytes = ValidationRom.LoadCleanUs().Span;
            FailIf(!bytes.Slice(0x0f * 0x4000 + 0x4f0, 4).SequenceEqual(new byte[] { 0x62, 0x2e, 0xa4, 0x7e }),
                "Clean-US enemyBoss_dead must retain its source entry at $0f:$44f0.");
            byte[] caller = [0x16, 0xd0, 0xcd, 0xf0, 0x44, 0xc9];
            for (int i = 0; i < caller.Length; i++) native[0xc100 + i] = caller[i];
            bool Dead() => boss is PumpkinHeadBoss pumpkin ? pumpkin.IsDead : ((EnemyCharacter)boss).IsDead;
            int updates = 0;
            void Compare()
            {
                updates++;
                if (native[0xd080] != 0) SomariaPrivate<FrontendRom>(native, "_rom").Call(0xc100, 0x0f);
                FailIf(Dead() != (native[0xd080] == 0) || _entities.EntityAdapters<BossDeathExplosionRoomEntity>().Count() != F1Count(native, 4),
                    $"ENEMY${test.Id:x2} boss-death admission must retain the parent until PART$04 succeeds, free={free}, update={updates}.");
                if (Dead())
                {
                    F1Birth(native);
                    var explosion = _entities.EntityAdapters<BossDeathExplosionRoomEntity>().Single();
                    int slot = _entities.PartSlots.RequireIndex(explosion), at = 0xd0c0+slot*256;
                    var physical = TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["part"][slot];
                    if (test.Id == 0x78)
                        foreach(var (field,offset) in new (string,int)[] { ("enabled",0),("id",1),("subid",2) })
                            FailIf(!physical.fields.TryGetValue(field,out var value)||Convert.ToInt32(value)!=native[at+offset],
                                $"Pumpkin ghost boss death original PART {field} differs.");
                    var effect=(BossDeathExplosionEffect)explosion.Node;
                    FailIf(effect.Visible!=((native[at+0x1a]&0x80)!=0),
                        $"Enemy {test.Id:x2} actual PART explosion admission visibility differs.");
                    if (effect.Visible)
                        foreach(var (field,offset) in new (string,int)[] { ("visible_flags",0x1a),("oam_flags",0x1c) })
                            FailIf(!physical.fields.TryGetValue(field,out var draw)||Convert.ToInt32(draw)!=native[at+offset],
                                $"Enemy {test.Id:x2} actual PART explosion {field} {draw}/{native[at+offset]}.");
                }
                if (!Dead())
                {
                    int timer = boss is PumpkinHeadBoss ? SomariaPrivate<int>(boss, "_ghostDeathCounter") : SomariaPrivate<int>(boss, "_deathCounter");
                    FailIf(timer != native[0xd086], $"ENEMY${test.Id:x2} boss explosion timer {timer}/{native[0xd086]} at update {updates} free={free}; failure must reload source counter1=$01 retry.");
                }
            }
            void Step(int count) => StepGameplayUpdates(count, Vector2.Zero, batched: batched, afterUpdate: Compare);
            Step(1); FailIf(Dead(), "Boss cannot retire before the terminal death update.");
            Step(1); Step(2);
            if (free == 0)
            {
                FailIf(Dead() || _entities.EntityAdapters<BossDeathExplosionRoomEntity>().Count() != 0,
                    "Full PART capacity must preserve a live retrying boss without an explosion.");
                _entities.RetireEntity(_entities.PartSlots.Resolve(0)!);
                for (int offset = 0; offset < 64; offset++) native[0xd0c0 + offset] = 0;
                Step(1); Step(2);
            }
            FailIf(!Dead() || _entities.EntityAdapters<BossDeathExplosionRoomEntity>().Count() != 1,
                "Released capacity must admit exactly one boss explosion and complete the deferred teardown.");
            _entities.Clear();
        }
    }
}
