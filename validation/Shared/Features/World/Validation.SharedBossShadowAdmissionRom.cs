namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedBossShadowAdmissionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        WithGameplayCheckpoint(game, root =>
        {
            var session = root._gameplaySession!;
            var world = session.Entities;
            var player = root._scene.Player;
            world.Clear();
            // stage the parent reference, then use the real shared part allocator
            // and scrolling update pass, as an incoming boss does.
            var position = new Vector2(120, 40);
            var unboundParent = new Node2D { Position = position };
            root.AddChild(unboundParent);
            foreach (int z in new[] { 0, -32 })
            foreach (int restriction in new[] { 0, 1, 2 })
            {
                world.Clear();
                var native = SharedNativeEnemyReference(session.Rooms, player, EnemyId.PolsVoice);
                world.ObjectGraphics.ClearResidentHeaders();
                int headers = session.Rooms.RuntimeState.FieldAddress("wLoadedObjectGfx");
                session.Rooms.RuntimeState.SetWramByte(headers - 2, 0);
                native.SetNativeByte(headers - 2, 0);
                for (int i = 0; i < 16; i++) native.SetNativeByte(headers + i, 0);
                if (restriction == 0) native.BeginScroll();
                else if (restriction == 1)
                {
                    root._scene.Dialogue.ShowMessage("Shadow pause.", player.Position.Y);
                    native.SetNativeByte(session.Rooms.RuntimeState.FieldAddress("wTextIsActive"), 1);
                }
                else
                {
                    session.Rooms.RuntimeState.SetField("wDisabledObjects", 8);
                    native.SetNativeByte(session.Rooms.RuntimeState.FieldAddress("wDisabledObjects"), 8);
                }
                const int parent = 0xd080;
                native[parent] = 0x11;
                native[parent + 1] = EnemyId.PolsVoice;
                native[parent + 11] = (byte)position.Y;
                native[parent + 13] = (byte)position.X;
                native[parent + 15] = unchecked((byte)z);
                FailIf(!world.TryCreatePart(new BossShadowSpawn(unboundParent, () => z, () => true, 2, 8)),
                    $"{game}: native shadow allocation failed.");
                var adapter = world.EntityAdapters<BossShadowRoomEntity>().Single();
                var shadow = (BossShadowEffect)adapter.Node;
                FailIf(shadow.NativeParentAddress is not null, $"{game}: unbound presentation parent must not fabricate a native slot.");
                int at = 0xd0c0 + world.PartSlots.RequireIndex(adapter) * 0x100;
                native[at] = 1;
                native[at + 1] = PartId.Shadow;
                native[at + 2] = 2;
                native[at + 3] = 8;
                native.Word(at + 0x16, parent);
                void Compare()
                {
                    var xy = new Vector2(native.Word(at + 12) / 256f, native.Word(at + 10) / 256f);
                    FailIf(shadow.NativeState != native[at + 4] ||
                        world.PartSlots.ReadPublishedEnabled(adapter) != native[at] ||
                        shadow.NativeVisibleFlags != native[at + 0x1a] ||
                        shadow.Visible != ((native[at + 0x1a] & 0x80) != 0) || shadow.Position != xy,
                        $"{game} z={z}/restriction={restriction}: shadow state/visible/position {shadow.NativeState}/{shadow.Visible}/{shadow.Position}, ROM {native[at + 4]}/${native[at + 0x1a]:x2}/{xy}.");
                    if (native[at + 4] != 0)
                    {
                        var shadowCapture = TasObjectSlots.CaptureSlot(session, player, true, "part", world.PartSlots.RequireIndex(adapter));
                        FailIf(!shadowCapture.fields.TryGetValue("z_fixed", out var groundZ) || Convert.ToInt32(groundZ) != unchecked((short)native.Word(at+14)),
                            $"{game}: shadow actual ground Z differs beneath parent Z={z}.");
                        FailIf(!shadowCapture.fields.TryGetValue("oam_flags", out var flags) ||
                            Convert.ToInt32(flags) != native[at + 0x1c] ||
                            shadowCapture.fields["sprite_tile_offset"] is not int tileBase || tileBase != (native[at + 0x1d] & 31),
                            $"{game}: shadow rendered palette/tile selection differs under the source admission gate.");
                    }
                }
                Compare();
                for (int i = 0; i < 2; i++)
                {
                    if (restriction == 0) world.DispatchScrollingObjects(player);
                    else world.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, player);
                    native.AdvanceParts();
                    Compare();
                }
                root._scene.Dialogue.Close();
                session.Rooms.RuntimeState.SetField("wDisabledObjects", 0);
            }

            // Check the production relationship against the original part
            // handler with a real bound parent, without stepping its AI.
            world.Clear();
            FailIf(!world.TrySpawnEnemy(EnemyId.PolsVoice, 0, position, "Shadow parent identity fixture", out string error), error);
            var parentActor = world.Entities<PolsVoiceCharacter>().Single();
            var binding = world.EnemySlots.OccupiedSlots().Single(pair => ReferenceEquals(pair.Entity?.PresentationNode, parentActor));
            int parentAt = 0xd080 + binding.Index * 0x100;
            var identityNative = SharedNativeEnemyReference(session.Rooms, player, EnemyId.PolsVoice);
            identityNative[parentAt] = 1;
            identityNative[parentAt + 1] = EnemyId.PolsVoice;
            identityNative[parentAt + 11] = (byte)position.Y;
            identityNative[parentAt + 13] = (byte)position.X;
            identityNative[parentAt + 15] = 0xe0;
            FailIf(!world.TryCreatePart(new BossShadowSpawn(parentActor, () => -32, () => true, 1, 8)),
                $"{game}: shadow identity fixture allocation failed.");
            var identityAdapter = world.EntityAdapters<BossShadowRoomEntity>().Single();
            var identityShadow = (BossShadowEffect)identityAdapter.Node;
            int part = world.PartSlots.RequireIndex(identityAdapter), partAt = 0xd0c0 + part * 0x100;
            identityNative[partAt] = 1;
            identityNative[partAt + 1] = PartId.Shadow;
            identityNative[partAt + 2] = 1;
            identityNative[partAt + 3] = 8;
            identityNative.Word(partAt + 0x16, parentAt);
            FailIf(identityShadow.NativeParentId is not null, $"{game}: shadow identity must be initialized by the part visit.");
            identityShadow.UpdateFrame();
            identityNative.AdvanceParts();
            var captured = TasObjectSlots.CaptureSlot(session, player, true, "part", part);
            FailIf(identityShadow.NativeParentId != identityNative[partAt + 0x30] ||
                !captured.fields.TryGetValue("var30", out var parentId) || Convert.ToInt32(parentId) != identityNative[partAt + 0x30],
                $"{game}: shadow must retain and publish its actual parent identity.");
            world.RetireEntity(binding.Entity!);
            identityNative[parentAt + 1] = 0;
            identityShadow.UpdateFrame();
            identityNative.AdvanceParts();
            FailIf(!identityShadow.Finished || identityNative[partAt] != 0,
                $"{game}: a retired parent must invalidate the shadow's identity guard.");

            if (game == OracleGame.Ages)
            {
                // ENEMY $73 uses a special combat descriptor, unlike Pols
                // Voice. Exercise the real child factory/address and native
                // PART $07 initializer before running any boss AI.
                world.Clear();
                root.LoadDebugRoom(4, 0x80);
                var spawner = world.Entities<ArmosWarriorActor>().Single(actor => actor.SubId == 0);
                FailIf(!world.TryCreateEnemy(new ArmosWarriorChildSpawn(spawner, 1)),
                    "Armos body identity fixture must use the native child allocation path.");
                var body = world.Entities<ArmosWarriorActor>().Single(actor => actor.SubId == 1);
                var bodyBinding = world.EnemySlots.OccupiedSlots().Single(pair => ReferenceEquals(pair.Entity?.Node, body));
                int bodyAt = 0xd080 + bodyBinding.Index * 0x100;
                var armosNative = SharedNativeEnemyReference(session.Rooms, player, AgesEnemyId.ArmosWarrior);
                armosNative[bodyAt] = 1;
                armosNative[bodyAt + 1] = AgesEnemyId.ArmosWarrior;
                armosNative[bodyAt + 2] = 1;
                armosNative[bodyAt + 11] = (byte)body.Position.Y;
                armosNative[bodyAt + 13] = (byte)body.Position.X;
                armosNative[bodyAt + 15] = 0xe0;
                FailIf(!world.TryCreatePart(new BossShadowSpawn(body, () => -32, () => !body.IsDead, 1, 8)),
                    "Armos body shadow allocation failed.");
                var bodyShadowBinding = world.EntityAdapters<BossShadowRoomEntity>().Single();
                var bodyShadow = (BossShadowEffect)bodyShadowBinding.Node;
                int bodyPart = world.PartSlots.RequireIndex(bodyShadowBinding);
                int bodyPartAt = 0xd0c0 + bodyPart * 0x100;
                armosNative[bodyPartAt] = 1;
                armosNative[bodyPartAt + 1] = PartId.Shadow;
                armosNative[bodyPartAt + 2] = 1;
                armosNative[bodyPartAt + 3] = 8;
                armosNative.Word(bodyPartAt + 0x16, bodyAt);
                bodyShadow.UpdateFrame();
                armosNative.AdvanceParts();
                var capture = TasObjectSlots.CaptureSlot(session, player, true, "part", bodyPart);
                FailIf(bodyShadow.NativeParentAddress != armosNative.Word(bodyPartAt + 0x16) ||
                    bodyShadow.NativeParentId != armosNative[bodyPartAt + 0x30] ||
                    !capture.fields.TryGetValue("var30", out var actualId) ||
                    Convert.ToInt32(actualId) != armosNative[bodyPartAt + 0x30],
                    "The actual Armos body must retain its source identity in the shadow's native guard.");
                world.RetireEntity(bodyBinding.Entity!);
                armosNative[bodyAt + 1] = 0;
                bodyShadow.UpdateFrame();
                armosNative.AdvanceParts();
                FailIf(!bodyShadow.Finished || armosNative[bodyPartAt] != 0,
                    "Retiring the actual Armos body must invalidate its shadow.");
                world.Clear();
            }
        });
    }
}
