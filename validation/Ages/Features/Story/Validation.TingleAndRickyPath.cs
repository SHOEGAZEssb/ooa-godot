namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateRooms079And089Interactions()
    {
        var tingleDatabase = new TingleDatabase();
        TingleRecord tingleRecord = tingleDatabase.Record;
        var tutorialDatabase = new CompanionTutorialDatabase(AgesGameContent.AssetRoot);
        CompanionTutorialRecord room079Tutorial =
            tutorialDatabase.GetRoomRecords(0, 0x79).Single();

        CompanionRuntimeState.Clear(
            _runtimeState, SpecialObjectId.Ricky);
        // this is the post-gloves visit; source rickyState0 otherwise selects state $0a.
        _saveData.WriteWramByte(AgesWramAddress.wCompanionStates, 0x20);
        CompanionRuntimeState.Remember(
            _runtimeState,
            SpecialObjectId.Ricky,
            0,
            0x79,
            // exercise state $0a from the valid upper-left ledge beside
            // Tingle; the source reads Ricky's live dismount position.
            new Vector2(0x28, 0x38));
        LoadValidationRoom(0, 0x79);
        _player.WarpTo(new Vector2(0x18, 0x70), recordSafe: false);

        TingleRoomEntity tingleEntity =
            _entities.Entities<TingleRoomEntity>().Single();
        var pendingRicky = _entities.EntityAdapters<RickyScriptedCompanionRoomEntity>().Single();
        CompanionTutorialRoomEntity tutorial079 =
            _entities.Entities<CompanionTutorialRoomEntity>().Single();
        FailIf(
            tingleEntity.Npc.Record is not
            {
                Group: 0, Room: 0x79, Id: AgesInteractionId.Tingle, SubId: 0x00,
                SpriteName: "spr_gorondance_tingle_write",
                TileBase: 4, Palette: 0,
                Implementation: NpcImplementationClassification.SpecializedNative
            } ||
            tingleEntity.State != 0 || tingleEntity.BalloonActive ||
            tingleEntity.ZFixed != 0 || tingleEntity.BalloonCounter != 0 ||
            tingleEntity.BalloonSpeedZ != 0 ||
            tingleEntity.Npc.ZIndex != ObjectDrawPriority.InFrontOfLinkZIndex ||
            tingleEntity.Grounded || tingleEntity.HasEnoughSeedTypes ||
            tutorial079.Record != room079Tutorial ||
            pendingRicky.RoomInitialization is not { Pending: true } || _runtimeState.ReadWramByte(0xd104) != 0,
            "Room 0:79 did not instantiate source-typed Tingle, balloon, " +
            "Ricky tutorial, and remembered dismounted Ricky state.");

        StepRoomEventFrames(1);
        FailIf(
            tingleEntity.State != 1 || tutorial079.State != 1 ||
            _entities.PartSlots.Resolve(0) is not TingleBalloonPartRoomEntity { State: 0 } ||
            _dialogue.IsOpen ||
            tingleEntity.Npc.ZIndex != ObjectDrawPriority.FixedHighPriorityZIndex,
            "Room 0:79 state-0 objects did not consume exactly one initial " +
            "update while retaining Tingle's source priority $00 above Link.");
        var balloonPart = (TingleBalloonPartRoomEntity)_entities.PartSlots.Resolve(0)!;
        var nativeBalloon = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0,
            (int)_player.Position.X, (int)_player.Position.Y);
        int nativeParent = 0xd040 + _entities.InteractionSlots.RequireIndex(tingleEntity) * 256;
        nativeBalloon[nativeParent] = 0x81;
        nativeBalloon[nativeParent + 1] = 0xc8;
        nativeBalloon[nativeParent + 0x0b] = (byte)tingleEntity.Npc.Position.Y;
        nativeBalloon[nativeParent + 0x0d] = (byte)tingleEntity.Npc.Position.X;
        nativeBalloon.AdvanceInteractions(_entities.FrameCounter);
        FailIf(_entities.PartSlots.ReadPublishedEnabled(balloonPart) != nativeBalloon[0xd0c0] ||
            nativeBalloon[0xd0c1] != PartId.TingleBalloon || nativeBalloon[0xd0c4] != 0,
            "The original Tingle handler must allocate its uninitialized PART.");
        void CheckTingle()
        {
            var snapshot = TasObjectSlots.CaptureSlot(_gameplaySession!, _player, true, "interaction", (nativeParent - 0xd040) / 256);
            foreach (var (name,offset) in new (string,int)[] { ("enabled",0),("id",1),("subid",2),("state",4),
                ("visible_flags",0x1a),("anim_counter",0x20),("anim_parameter",0x21) })
                FailIf(!snapshot.fields.TryGetValue(name,out var value) || Convert.ToInt32(value) != nativeBalloon[nativeParent+offset],
                    $"Tingle actual physical {name} differs in state {tingleEntity.State}.");
            FailIf(Convert.ToInt32(snapshot.fields["x_fixed"]) != nativeBalloon.Word(nativeParent+12) ||
                Convert.ToInt32(snapshot.fields["y_fixed"]) != nativeBalloon.Word(nativeParent+10) ||
                Convert.ToInt32(snapshot.fields["z_fixed"]) != (short)nativeBalloon.Word(nativeParent+14),
                "Tingle's native logical position differs.");
            if (tingleEntity.State == 3)
                FailIf(Convert.ToInt32(snapshot.fields["counter1"]) != nativeBalloon[nativeParent+6] ||
                    Convert.ToInt32(snapshot.fields["speed_z"]) != (short)nativeBalloon.Word(nativeParent+0x14),
                    "Tingle's real fall wait and vertical speed differ.");
        }
        CheckTingle();
        for (int tick = 0; tick < 55; tick++)
        {
            StepRoomEventFrames(1);
            nativeBalloon.AdvanceParts(_entities.FrameCounter);
            FailIf(_entities.PartSlots.ReadPublishedEnabled(balloonPart) != nativeBalloon[0xd0c0] ||
                balloonPart.State != nativeBalloon[0xd0c4] ||
                balloonPart.Counter != nativeBalloon[0xd0c6] ||
                balloonPart.ZFixed != unchecked((short)nativeBalloon.Word(0xd0ce)) ||
                balloonPart.SpeedZ != unchecked((short)nativeBalloon.Word(0xd0d4)) ||
                tingleEntity.ZFixed != unchecked((short)nativeBalloon.Word(nativeParent + 0x0e)),
                $"PART $44 native position/counter publication differs on update {tick + 1}.");
            CheckTingle();
        }
        RickyCompanionRoomEntity room079Ricky = _entities.Entities<RickyCompanionRoomEntity>().Single();
        FailIf(
            tingleEntity.BalloonCounter != 1 ||
            tingleEntity.BalloonSpeedZ != -0x10,
            "PART_TINGLE_BALLOON reversed before its source $38-update counter.");
        StepRoomEventFrames(1);
        nativeBalloon.AdvanceParts(_entities.FrameCounter);
        FailIf(
            tingleEntity.BalloonCounter != 0x38 ||
            tingleEntity.BalloonSpeedZ != 0x10,
            "PART_TINGLE_BALLOON did not reverse speedZ on update $38.");

        Rect2 balloonHitbox = new(
            tingleEntity.Npc.Position - new Vector2(4, 4),
            new Vector2(8, 8));
        var projectileHitSpawns = new List<RoomEntitySpawn>();
        bool projectileBalloonHit = tingleEntity.ApplyItemCollision(
            RoomEntityItemCollision.SwordBeam,
            balloonHitbox,
            tingleEntity.Npc.Position,
            damage: 4,
            projectileHitSpawns);
        FailIf(
            ObjectCollisionDatabase.For(AgesGameContent.AssetRoot).PartEnabled(tingleRecord.BalloonPart, 0x19) ||
            projectileBalloonHit || projectileHitSpawns.Count != 0 ||
            tingleEntity.State != 1 || !tingleEntity.BalloonActive,
            "ITEMCOLLISION_SWORD_BEAM $19 used by ITEM_SWORD_BEAM $27 and " +
            "ITEM_RICKY_TORNADO $2a popped PART_TINGLE_BALLOON $44 despite " +
            "its zero source active-collision bit.");
        bool groundedBalloonHit = _entities.ApplySwordHit(
            balloonHitbox,
            tingleEntity.Npc.Position,
            damage: 1,
            EnemyKnockbackStrength.Normal,
            itemZ: -2);
        _entities.ResolvePostObjectCollisions(_player);
        FailIf(
            groundedBalloonHit || balloonPart.HitPending || tingleEntity.State != 1 ||
            !tingleEntity.BalloonActive ||
            tingleEntity.CollisionZ != tingleEntity.ZFixed >> 8,
            "A grounded Link sword reached PART_TINGLE_BALLOON despite the " +
            "source Object.zh collision window.");

        int explosionCount =
            _entities.Entities<InteractionExplosionEffect>().Count;
        int explosionSounds =
            _sound.PlayRequestsFor(SoundId.SndExplosion);
        int balloonZAtHit = tingleEntity.CollisionZ;
        _entities.ApplySwordHit(
            balloonHitbox,
            tingleEntity.Npc.Position,
            damage: 1,
            EnemyKnockbackStrength.Normal,
            itemZ: tingleEntity.CollisionZ);
        _entities.ResolvePostObjectCollisions(_player);
        FailIf(!balloonPart.HitPending || tingleEntity.State != 1 || !tingleEntity.BalloonActive ||
            _entities.Entities<InteractionExplosionEffect>().Count != explosionCount,
            "An airborne sword hit must publish the balloon's pending PART status before its next visit.");

        // Execute the original PART's hit handler, then the parent visit.
        nativeBalloon[0xd0ea] = 0x84;
        StepRoomEventFrames(1);
        nativeBalloon.AdvanceParts(_entities.FrameCounter);
        nativeBalloon.AdvanceInteractions(_entities.FrameCounter);
        FailIf(tingleEntity.State != 3 || nativeBalloon[nativeParent + 4] != 3 ||
            tingleEntity.BalloonActive || nativeBalloon[0xd0c0] != 0 ||
            _entities.Entities<InteractionExplosionEffect>().Count != explosionCount + 1,
            "The next PART visit must pop the balloon, allocate the explosion and let Tingle start his fall wait.");

        InteractionExplosionEffect balloonExplosion =
            _entities.Entities<InteractionExplosionEffect>().Single();
        FailIf(
            balloonExplosion.Position !=
                tingleEntity.Npc.Position + new Vector2(
                    tingleRecord.ExplosionXOffset,
                    tingleRecord.ExplosionYOffset) ||
            balloonExplosion.ZOffset != balloonZAtHit ||
            balloonExplosion.ObjectScreenPosition !=
                tingleEntity.Npc.Position + new Vector2(
                    tingleRecord.ExplosionXOffset,
                    tingleRecord.ExplosionYOffset + balloonZAtHit) ||
            balloonExplosion.RenderedTextureOrigin !=
                balloonExplosion.ObjectScreenPosition +
                    new Vector2(-16, -16) ||
            balloonExplosion.ZIndex != ObjectDrawPriority.InFrontOfLinkZIndex ||
            !balloonExplosion.Visible ||
            balloonExplosion.ElapsedUpdates != 1 ||
            balloonExplosion.AnimationFrame != 0 ||
            balloonExplosion.TextureSize != new Vector2(32, 32) ||
            ComputeTexturePixelHash(balloonExplosion.CurrentTexture) != 0x510f3c7716debcb4UL ||
            _sound.PlayRequestsFor(SoundId.SndExplosion) !=
                explosionSounds + 1,
            "PART_TINGLE_BALLOON did not allocate visible INTERAC_EXPLOSION " +
            "$56 at offset `$f000, copied Object.z, var03 `$01 priority, " +
            "and source frame " +
            $"0 (texture={ComputeTexturePixelHash(balloonExplosion.CurrentTexture):x16}).");

        FailIf(
            tingleEntity.State != 3 ||
            tingleEntity.BalloonCounter != tingleRecord.FallWait ||
            tingleEntity.Npc.CurrentScriptAnimationSource !=
                tingleDatabase.Animation("tingle", 2),
            "Tingle's popped-balloon state did not install animation $02/wait 15.");
        for (int tick = 0; tick < tingleRecord.FallWait; tick++)
        {
            StepRoomEventFrames(1);
            nativeBalloon.AdvanceInteractions(_entities.FrameCounter);
        }
        FailIf(
            tingleEntity.Grounded || tingleEntity.BalloonCounter != 0,
            "Tingle began falling before all 15 source wait updates elapsed.");
        FailIf(
            balloonExplosion.ElapsedUpdates != 16 ||
            balloonExplosion.AnimationFrame != 3 ||
            balloonExplosion.AnimationParameter != 0,
            "INTERAC_EXPLOSION $56 did not follow its imported 4/4/3/7 " +
            "animation counters during Tingle's 15-update fall wait.");
        int fallUpdates = 0;
        while (!tingleEntity.Grounded && fallUpdates < 100)
        {
            StepRoomEventFrames(1);
            nativeBalloon.AdvanceInteractions(_entities.FrameCounter);
            fallUpdates++;
            CheckTingle();
            FailIf(tingleEntity.State != nativeBalloon[nativeParent + 4] ||
                tingleEntity.ZFixed != unchecked((short)nativeBalloon.Word(nativeParent + 0x0e)),
                $"Tingle's native fall differs on update {fallUpdates}.");
        }
        FailIf(
            fallUpdates != 26 || !tingleEntity.Grounded ||
            tingleEntity.ZFixed != 0 ||
            tingleEntity.Npc.ZIndex != ObjectDrawPriority.FixedHighPriorityZIndex ||
            _entities.Entities<InteractionExplosionEffect>().Count != 0 ||
            tingleEntity.Npc.CurrentScriptAnimationSource !=
                tingleDatabase.Animation("tingle", 1),
            $"Tingle's $10-gravity fall landed after {fallUpdates} updates " +
            "instead of 26 or changed priority before state 4 ran.");

        StepRoomEventFrames(1);
        FailIf(
            tingleEntity.Npc.ZIndex != ObjectDrawPriority.BehindLinkZIndex,
            "Tingle's first grounded interactionAnimateAsNpc update did not " +
            "replace fixed airborne priority with Link-relative ordering.");

        tingleEntity.StartKooloo();
        // native $d0:$01 precedes Tingle and deletes after Ricky crosses its
        // threshold. Reusing $d2 is below Tingle's $d3 cursor; $d4/$d5 run now.
        FailIf(!tutorial079.Finished || _entities.InteractionSlots.RequireIndex(tingleEntity) != 3,
            "Room $0:$79 must release tutorial slot $d2 before Tingle's $d3 sparkle allocation.");
        for (int update = 0; update < 59; update++)
        {
            StepRoomEventFrames(1);
            FailIf(
                _entities.Entities<InteractionSparkleEffect>().Count != 0,
                "INTERAC_TINGLE $c8:$00 created a kooloo-limpah sparkle " +
                "before animation $03's 60-update parameter-$01 boundary.");
        }
        StepRoomEventFrames(1);
        InteractionSparkleEffect[] koolooSparkles =
            _entities.Entities<InteractionSparkleEffect>().ToArray();
        Vector2[] expectedKoolooSparklePositions =
            tingleRecord.KoolooSparkleOffsets
                .Select(offset => tingleEntity.Npc.Position + offset)
                .ToArray();
        ulong[] sparkleHashes = koolooSparkles.Select(sparkle => ComputeTexturePixelHash(sparkle.CurrentTexture)).ToArray();
        FailIf(
            tingleRecord.KoolooSparkleInteraction != 0x84 ||
            tingleRecord.KoolooSparkleSubId != 0x00 ||
            tingleRecord.KoolooSparkleAngle != 0x10 ||
            koolooSparkles.Length != 3 ||
            !koolooSparkles.Select(sparkle => sparkle.Position)
                .SequenceEqual(expectedKoolooSparklePositions) ||
            !koolooSparkles.Select(sparkle => _entities.InteractionSlot(sparkle))
                .SequenceEqual([2, 4, 5]) ||
            !koolooSparkles.Select(sparkle => sparkle.ElapsedUpdates)
                .SequenceEqual([0, 1, 1]) ||
            !koolooSparkles.Select(sparkle => sparkle.Visible)
                .SequenceEqual([false, true, true]) ||
            koolooSparkles.Any(sparkle =>
                sparkle.SourceAngle != 0x10 ||
                sparkle.NativeVar03 != 0 ||
                sparkle.ZIndex != ObjectDrawPriority.BehindLinkZIndex ||
                sparkle.Finished || sparkle.AnimationFrame != 0 ||
                sparkle.AnimationParameter != 0 ||
                sparkle.RenderedTextureOrigin !=
                    sparkle.Position - new Vector2(16, 16) ||
                sparkle.TextureSize != new Vector2(32, 32)) ||
            sparkleHashes.Any(hash => hash != 0x9fab991cab9cedd0UL) ||
            tingleEntity.ZFixed != tingleRecord.KoolooSpeedZ,
            "Tingle's animation-$03 cue did not create the three native " +
            "INTERAC_SPARKLE $84:$00 children at $e800/$f008/$f0f8, " +
            "retain $d2/$d4/$d5 birth timing and angle $10/behind-Link priority, then apply " +
            $"-$0200 Z motion (positions=" +
            $"{string.Join(';', koolooSparkles.Select(s => s.Position))}, " +
            $"hashes={string.Join(';', sparkleHashes.Select(hash => hash.ToString("x16")))}, z={tingleEntity.ZFixed}, " +
            $"children={string.Join(';', koolooSparkles.Select(s =>
                $"a{s.SourceAngle:x2}/z{s.ZIndex}/u{s.ElapsedUpdates}/v{s.Visible}/f{s.Finished}/frame{s.AnimationFrame}/param{s.AnimationParameter}/origin{s.RenderedTextureOrigin}/size{s.TextureSize}"))}).");
        int koolooCleanupUpdates = 0;
        while ((tingleEntity.KoolooActive ||
            _entities.Entities<InteractionSparkleEffect>().Count != 0) &&
            koolooCleanupUpdates < 100)
        {
            StepRoomEventFrames(1);
            koolooCleanupUpdates++;
        }
        FailIf(
            tingleEntity.KoolooActive || !tingleEntity.KoolooComplete ||
            _entities.Entities<InteractionSparkleEffect>().Count != 0 ||
            koolooCleanupUpdates != 37 ||
            tingleEntity.Npc.CurrentScriptAnimationSource !=
                tingleDatabase.Animation("tingle", 1),
            "Tingle or the three always-update INTERAC_SPARKLE $84:$00 " +
            "children did not retire on their source animation parameters " +
            $"after 37 updates including the deferred $d2 birth (actual={koolooCleanupUpdates}).");

        TingleEvent tingleEvent = _roomEvents.Get<TingleEvent>();
        FailIf(!ReferenceEquals(tingleEvent.Actor, tingleEntity) ||
            !tingleEvent.TryInteractNpc(tingleEntity.Npc), "Tingle's native A-button request was rejected.");
        StepRoomEventFrames(1);
        var protection = new LinkCollisionRom();
        protection.Call(0x4177, bank: 0x0c); // checkabutton's original active-Link helper
        FailIf(_dialogue.IsOpen || tingleEvent.Stage != TingleEventStage.ItemChecked ||
            unchecked((byte)(int)_player.InvincibilityFrames) != protection[0xd02b],
            "checkabutton must protect Link before jumpifitemobtained yields on the first meeting.");
        StepRoomEventFrames(1);
        FailIf(
            !_dialogue.ChoiceActive ||
            _dialogue.CurrentMessage !=
                DialogueBox.PlainText(tingleDatabase.Text(0x1e00)) ||
            !_saveData.HasGlobalFlag(tingleRecord.MetFlag),
            "Tingle's first A-button interaction did not set GLOBALFLAG_MET_TINGLE " +
            "and open TX_1e00's friendship choice.");
        _dialogue.SubmitChoiceForValidation(1);
        StepRoomEventFrames(3);
        FailIf(
            tingleEvent.Stage != TingleEventStage.EndText ||
            _dialogue.CurrentMessage !=
                DialogueBox.PlainText(tingleDatabase.Text(0x1e03)),
            "Declining Tingle's friendship did not select TX_1e03.");
        _dialogue.Close();
        StepRoomEventFrames(4);
        FailIf(_dialogue.IsOpen || !tingleEntity.KoolooActive,
            "Kooloo text opened before native checktext/callscript/write/setanimation visits.");
        StepRoomEventFrames(1);
        FailIf(
            tingleEvent.Stage != TingleEventStage.KoolooText ||
            !tingleEntity.KoolooActive || !_dialogue.IsOpen ||
            !_dialogue.CurrentMessage.StartsWith(
                "Tingle, Tingle!\nKooloo-Limpah!", StringComparison.Ordinal) ||
            !_dialogue.CurrentMessage.Contains(
                "These are the\nmagic words", StringComparison.Ordinal),
            "TX_1e05 did not expand its source TX_1e0c call or start animation $03.");
        _dialogue.Close();
        StepRoomEventFrames(1);
        int koolooUpdates = 0;
        while (tingleEvent.Stage != TingleEventStage.Inactive && koolooUpdates < 200)
        {
            StepRoomEventFrames(1);
            koolooUpdates++;
        }
        FailIf(
            tingleEvent.Stage != TingleEventStage.Inactive ||
            tingleEntity.KoolooActive || !tingleEntity.KoolooComplete,
            "The declined-friend kooloo-limpah animation did not return to Tingle's loop.");

        FailIf(!tingleEvent.TryInteractNpc(tingleEntity.Npc), "Tingle's repeat A-button request was rejected.");
        StepRoomEventFrames(2);
        FailIf(
            !_dialogue.ChoiceActive ||
            _dialogue.CurrentMessage !=
                DialogueBox.PlainText(tingleDatabase.Text(0x1e01)),
            "Met Tingle did not use TX_1e01 for the repeated friendship offer.");
        _dialogue.SubmitChoiceForValidation(0);
        StepRoomEventFrames(3);
        FailIf(
            tingleEvent.Stage != TingleEventStage.FriendAcceptedText ||
            _dialogue.CurrentMessage !=
                DialogueBox.PlainText(tingleDatabase.Text(0x1e02)),
            "Accepting Tingle's friendship did not show TX_1e02.");
        _dialogue.Close();
        StepRoomEventFrames(1); // checktext yields before giveitem.
        FailIf(_entities.Entities<GroundTreasurePickup>().Count != 0, "Tingle's chart appeared during checktext.");
        StepRoomEventFrames(1);
        GroundTreasurePickup chart =
            _entities.Entities<GroundTreasurePickup>().Single();
        AdvanceRewardToHeldForValidation(chart, _entities);
        FailIf(
            tingleEvent.Stage != TingleEventStage.ChartReward ||
            !_inventory.HasTreasure(tingleRecord.IslandChartTreasure) ||
            !chart.Held || !_dialogue.IsOpen,
            "tingleScript did not grant and hold the Island Chart after TX_1e02.");

        _dialogue.Close();
        _interactions.Update(1.0 / 60.0, _player);
        StepRoomEventFrames(5);
        FailIf(
            tingleEvent.Stage != TingleEventStage.PostChartText ||
            _dialogue.CurrentMessage !=
                DialogueBox.PlainText(tingleDatabase.Text(0x1e04)),
            "Closing the Island Chart reward did not advance to TX_1e04.");
        _dialogue.Close();
        StepRoomEventFrames(3);
        FailIf(_dialogue.IsOpen || !tingleEntity.KoolooActive,
            "Kooloo text opened before native callscript/write/setanimation visits.");
        StepRoomEventFrames(1);
        FailIf(
            tingleEvent.Stage != TingleEventStage.KoolooText ||
            !_dialogue.IsOpen || !tingleEntity.KoolooActive,
            "The chart path did not call Tingle's kooloo-limpah sequence.");
        _dialogue.Close();
        StepRoomEventFrames(1);
        int chartKoolooUpdates = 0;
        while (tingleEvent.Stage != TingleEventStage.PostChartWait &&
            chartKoolooUpdates < 200)
        {
            StepRoomEventFrames(1);
            chartKoolooUpdates++;
        }
        FailIf(
            tingleEvent.Stage != TingleEventStage.PostChartWait ||
            tingleEvent.Counter != tingleRecord.PostChartWait,
            "The post-chart animation did not install the exact wait 60.");
        StepRoomEventFrames(tingleRecord.PostChartWait - 1);
        FailIf(
            tingleEvent.Counter != 1 ||
            room079Ricky.Phase != RickyCompanionPhase.Waiting,
            "tingleScript retired Ricky before all 60 post-chart updates elapsed.");
        byte priorMenu = _runtimeState.ReadField("wMenuDisabled");
        StepRoomEventFrames(1);
        FailIf(
            tingleEvent.Stage != TingleEventStage.RickyDepartureState ||
            room079Ricky.Phase != RickyCompanionPhase.Waiting ||
            _runtimeState.ReadWramByte(0xd103) != 2 || _runtimeState.ReadField("wDisabledObjects") != 0x11 ||
            _runtimeState.ReadField("wMenuDisabled") != priorMenu,
            "Tingle's native var03 write and disabled-object command must precede the state write.");
        StepRoomEventFrames(1);
        FailIf(
            tingleEvent.Stage != TingleEventStage.Inactive ||
            room079Ricky.Phase != RickyCompanionPhase.Scripted ||
            _runtimeState.ReadWramByte(0xd103) != 2 || _runtimeState.ReadField("wDisabledObjects") != 0x11 ||
            _runtimeState.ReadField("wMenuDisabled") != priorMenu,
            "tingleScript did not write Ricky's departure state on the visit after wait 60.");
        StepRoomEventFrames(1);
        FailIf(
            !_dialogue.IsOpen ||
            _dialogue.CurrentMessage !=
                DialogueBox.PlainText(tingleDatabase.Text(0x2006)),
            "Ricky's Tingle departure did not show imported TX_2006.");
        _dialogue.Close();
        StepRoomEventFrames(1);
        int departureUpdates = 0;
        int observedDepartureStage = _runtimeState.ReadWramByte(0xd103);
        var departureTransitions = new List<(
            int Stage,
            int Updates,
            Vector2 Position,
            int Z,
            int Counter,
            int Animation,
            int Angle)>
        {
            (observedDepartureStage, 0, room079Ricky.PrecisePosition,
                room079Ricky.ZFixed, _runtimeState.ReadWramByte(0xd106),
                room079Ricky.AnimationIndex,
                _runtimeState.ReadWramByte(0xd109))
        };
        while (!room079Ricky.Finished && departureUpdates < 300)
        {
            StepRoomEventFrames(1);
            departureUpdates++;
            if (!room079Ricky.Finished && _runtimeState.ReadWramByte(0xd103) != observedDepartureStage)
            {
                observedDepartureStage = _runtimeState.ReadWramByte(0xd103);
                departureTransitions.Add((observedDepartureStage,
                    departureUpdates, room079Ricky.PrecisePosition,
                    room079Ricky.ZFixed,
                    _runtimeState.ReadWramByte(0xd106),
                    room079Ricky.AnimationIndex,
                    _runtimeState.ReadWramByte(0xd109)));
            }
        }
        Vector2 cliffStart = new(20.203125f, 64.484375f);
        Vector2 cliffLanding = new(20.203125f, 95.734375f);
        FailIf(
            !room079Ricky.Finished ||
            departureUpdates != 187 ||
            departureTransitions.Count != 4 ||
            departureTransitions[0] is not
                { Stage: 4, Updates: 0, Position: var departureStart,
                    Z: 0, Counter: 8, Animation: 0x07, Angle: 0x14 } ||
            departureStart != new Vector2(0x28, 0x38) ||
            departureTransitions[1] is not
                { Stage: 5, Updates: 40, Position: var observedCliffStart,
                    Z: 0, Counter: 8, Animation: 0x11, Angle: ObjectAngle.Down } ||
            observedCliffStart != cliffStart ||
            departureTransitions[2] is not
                { Stage: 6, Updates: 65, Position: var landed,
                    Z: 0, Counter: 8, Animation: 0x18, Angle: ObjectAngle.Down } ||
            landed != cliffLanding ||
            departureTransitions[3] is not
                { Stage: 7, Updates: 147, Position: var exitStart,
                    Z: 0, Counter: 8, Animation: 0x07, Angle: ObjectAngle.Down } ||
            exitStart != cliffLanding ||
            room079Ricky.PrecisePosition !=
                new Vector2(20.203125f, 143.734375f) ||
            (_saveData.ReadWramByte(AgesWramAddress.wCompanionStates) & 0x40) == 0 ||
            CompanionRuntimeState.AnyActive(_runtimeState) ||
            _runtimeState.ReadWramByte(0xd103)!=0 || _runtimeState.ReadWramByte(0xd106)!=0 || _runtimeState.ReadWramByte(0xd109)!=0 ||
            CompanionRuntimeState.ReadRemembered(_runtimeState).Id != 0,
            "Ricky's room 0:79 departure diverged from state-$0a's " +
            "$14 cliff path, $18 farewell punch, $10 exit hops, or " +
            "wRickyState/live-companion cleanup. Trace: " +
            string.Join(" | ", departureTransitions.Select(transition =>
                $"${transition.Stage:x2}@{transition.Updates}:" +
                $"{transition.Position}/z={transition.Z}/" +
                $"c={transition.Counter}/a=${transition.Animation:x2}/" +
                $"angle=${transition.Angle:x2}")) +
            $" | finish@{departureUpdates}:{room079Ricky.PrecisePosition}");

        // isolate the script's unchecked writer after the real conversation proved reachability.
        int departureWrite = tingleDatabase.Commands.ToList().FindIndex(command =>
            command is CutsceneWriteMemoryCommand { Binding: "w1Companion.var03" });
        tingleEvent.Runner.Start(tingleDatabase.Commands, departureWrite);
        tingleEntity.NativeScriptState[0x46] = 1; // source wait60 final countdown visit.
        try
        {
            byte inactiveMenu = _runtimeState.ReadField("wMenuDisabled");
            StepRoomEventFrames(2);
            FailIf(_runtimeState.ReadWramByte(0xd100)!=0 || _runtimeState.ReadWramByte(0xd101)!=0 ||
                _runtimeState.ReadWramByte(0xd103)!=2 || _runtimeState.ReadWramByte(0xd104)!=0x0a ||
                _runtimeState.ReadField("wDisabledObjects")!=0x11 || _runtimeState.ReadField("wMenuDisabled")!=inactiveMenu ||
                _entities.IsSpecialObjectOwner(room079Ricky),
                "tingleScript must preserve its unchecked native writes without allocating a body in an inactive D1 slot.");
        }
        finally
        {
            _runtimeState.SetWramByte(0xd103,0);_runtimeState.SetWramByte(0xd104,0);
            _runtimeState.SetField("wDisabledObjects",0);_runtimeState.SetField("wMenuDisabled",0);
        }

        void ValidateUpgrade(bool cancelGlow)
        {
            _dialogue.Close();
            _saveData.SetGlobalFlag(tingleRecord.UpgradeFlag, false);
            CompanionRuntimeState.Clear(
                _runtimeState, SpecialObjectId.Ricky);
            CompanionRuntimeState.ForgetRemembered(_runtimeState);
            if (_inventory.SeedSatchelLevel == 0)
                _inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
            _inventory.GiveTreasure(TreasureId.EmberSeeds + 1, 1);
            _inventory.GiveTreasure(TreasureId.EmberSeeds + 2, 1);
            LoadValidationRoom(0, 0x79);
            TingleRoomEntity upgradeTingle =
                _entities.Entities<TingleRoomEntity>().Single();
            StepRoomEventFrames(2);
            var upgradeHitSpawns = new List<RoomEntitySpawn>();
            upgradeTingle.ApplySwordHit(
                new Rect2(
                    upgradeTingle.Npc.Position - new Vector2(4, 4),
                    new Vector2(8, 8)),
                upgradeTingle.Npc.Position,
                1,
                EnemyKnockbackStrength.Normal,
                upgradeHitSpawns);
            StepRoomEventFrames(1 + tingleRecord.FallWait);
            int upgradeFallUpdates = 0;
            while (!upgradeTingle.Grounded && upgradeFallUpdates < 100)
            {
                StepRoomEventFrames(1);
                upgradeFallUpdates++;
            }
            FailIf(
                !upgradeTingle.Grounded || !upgradeTingle.HasEnoughSeedTypes ||
                _inventory.SeedSatchelLevel != 1,
                "Tingle did not snapshot three obtained seed types with a level-1 Satchel.");

            TingleEvent upgradeEvent = _roomEvents.Get<TingleEvent>();
            FailIf(!upgradeEvent.TryInteractNpc(upgradeTingle.Npc), "Tingle's upgrade A-button request was rejected.");
            // jumpifitemobtained and the var3d jump table each yield.
            StepRoomEventFrames(3);
            FailIf(
                upgradeEvent.Stage != TingleEventStage.SatchelPrompt ||
                !_dialogue.ChoiceActive ||
                _dialogue.CurrentMessage !=
                    DialogueBox.PlainText(tingleDatabase.Text(0x1e06)),
                "The chart-owned, three-seed-type path did not open TX_1e06.");
            _dialogue.SubmitChoiceForValidation(0);
            StepRoomEventFrames(2);
            FailIf(
                upgradeEvent.Stage != TingleEventStage.UpgradeAcceptedText ||
                !_saveData.HasGlobalFlag(tingleRecord.UpgradeFlag) ||
                _dialogue.CurrentMessage !=
                    DialogueBox.PlainText(tingleDatabase.Text(0x1e07)),
                "Accepting Tingle's Satchel offer did not set global flag $46 and show TX_1e07.");
            _dialogue.Close();
            StepRoomEventFrames(2);
            FailIf(_dialogue.IsOpen || !upgradeTingle.KoolooActive,
                "Upgrade textbox opened before native write/setanimation visits.");
            StepRoomEventFrames(1);
            FailIf(
                upgradeEvent.Stage != TingleEventStage.UpgradeAnnouncement ||
                !upgradeTingle.KoolooActive ||
                _dialogue.CurrentMessage !=
                    DialogueBox.PlainText(tingleDatabase.Text(0x1e0c)),
                "The Satchel path did not pair animation $03 with TX_1e0c.");
            _dialogue.Close();
            StepRoomEventFrames(1);
            int upgradeKoolooUpdates = 0;
            while (upgradeEvent.Stage != TingleEventStage.UpgradeGlowWait &&
                upgradeKoolooUpdates < 200)
            {
                StepRoomEventFrames(1);
                upgradeKoolooUpdates++;
            }
            FailIf(
                upgradeEvent.Stage != TingleEventStage.UpgradeGlowWait ||
                upgradeEvent.Counter != tingleRecord.UpgradeGlowWait,
                "The Satchel animation did not install the exact wait 120.");
            TimedSparkleRoomEntity glow = _entities.Entities<TimedSparkleRoomEntity>().Single();
            int glowBirthDelay = glow.NativeInitializationPending ? 1 : 0;
            if (glowBirthDelay != 0)
            {
                FailIf(glow.Visible || _entities.InteractionSlots.RequireIndex(glow) >=
                    _entities.InteractionSlots.RequireIndex(upgradeTingle),
                    "A reused earlier glow slot must wait for its next state-zero visit.");
                StepRoomEventFrames(1);
            }
            Vector2 glowPosition = _player.Position.Floor();
            FailIf(glow.Position != glowPosition || !glow.Visible ||
                glow.RemainingUpdates != 120 || glow.AnimationFrame != 0 ||
                tingleDatabase.UpgradeGlowVisual.SourceOffset != 0x1c00 ||
                glow.CurrentTexture.GetSize() != new Vector2(48, 48) ||
                glow.TextureOffset != new Vector2(-24, -24) ||
                glow.ZIndex != ObjectDrawPriority.FixedHighPriorityZIndex ||
                !glow.CurrentTexture.GetImage().GetUsedRect().HasArea(),
                "Room 0:79 must initialize visible $84:$04 at Link's Y/X, above Link, without consuming counter1.");
            if (cancelGlow)
            {
                StepRoomEventFrames(10);
                upgradeEvent.Cancel();
                StepRoomEventFrames(1);
                FailIf(_entities.Entities<TimedSparkleRoomEntity>().Count != 0 ||
                    _inventory.SeedSatchelLevel != 1,
                    "Cancelling Tingle's upgrade must remove $84:$04 without granting the Satchel.");
                LoadValidationRoom(0, 0x89);
                LoadValidationRoom(0, 0x79);
                FailIf(_entities.Entities<TimedSparkleRoomEntity>().Count != 0,
                    "Tingle's cancelled $84:$04 glow leaked across room re-entry.");
                return;
            }
            ulong firstGlowPixels = OracleGraphicsCache.PixelHash(glow.CurrentTexture.GetImage());
            for (int elapsed = 1; elapsed < 120 - glowBirthDelay; elapsed++)
            {
                StepRoomEventFrames(1);
                FailIf(glow.RemainingUpdates != 120 - elapsed ||
                    glow.Position != glowPosition || glow.AnimationFrame != (elapsed / 4) % 2 ||
                    glow.Visible != ((_entities.FrameCounter & 1) == 0),
                    $"Room 0:79 $84:$04 lost stationary position, four-update animation, global flicker, or counter1 at update ${elapsed:x2}.");
                if (elapsed == 4)
                    FailIf(OracleGraphicsCache.PixelHash(glow.CurrentTexture.GetImage()) == firstGlowPixels,
                        "Room 0:79 $84:$04 animation did not render distinct source OAM frames.");
            }
            FailIf(
                upgradeEvent.Counter != 1 || _inventory.SeedSatchelLevel != 1,
                "Tingle granted the Satchel upgrade before all 120 glow updates elapsed.");
            StepRoomEventFrames(1);
            GroundTreasurePickup satchelUpgrade =
                _entities.Entities<GroundTreasurePickup>().Single();
            AdvanceRewardToHeldForValidation(satchelUpgrade, _entities);
            FailIf(
                upgradeEvent.Stage != TingleEventStage.UpgradeReward ||
                _inventory.SeedSatchelLevel != 2 || !satchelUpgrade.Held ||
                !_dialogue.IsOpen || _entities.Entities<TimedSparkleRoomEntity>().Count != 0,
                "Tingle did not grant TREASURE_OBJECT_SEED_SATCHEL_UPGRADE after wait 120.");
            _dialogue.Close();
            _interactions.Update(1.0 / 60.0, _player);
            StepRoomEventFrames(4);
            FailIf(
                upgradeEvent.Stage != TingleEventStage.Inactive ||
                _inventory.EmberSeeds != 0x50 ||
                _inventory.ScentSeeds != 0x50 ||
                _inventory.PegasusSeeds != 0x50,
                "refillSeedSatchel did not refill each obtained type to level-2 capacity.");
        }
        ValidateUpgrade(cancelGlow: true);
        ValidateUpgrade(cancelGlow: false);

        GD.Print(
            "Validated room 0:79 Tingle `$c8:$00 + balloon `$44, " +
            "three `$84:$00 kooloo sparkles, the `$84:$04 pre-upgrade glow's " +
            "source OAM, four-update animation, global flicker and 120-update lifetime, friend/chart/Satchel/kooloo/" +
            "Ricky-departure script paths and companion tutorial `$d0:$01.");
        ValidateTingleNativeScriptYields();

    }

    [Godot.IgnoreMember]
    private void ValidateTingleNativeScriptYields()
    {
        ReinitializeGameplayForValidation();
        LoadValidationRoom(0, 0x79);
        _player.WarpTo(new(24, 112));
        StepGameplayUpdates(2, Vector2.Zero);
        var actor = _entities.Entities<TingleRoomEntity>().Single();
        FailIf(!actor.ApplySwordHit(new Rect2(actor.Npc.Position - new Vector2(4,4), new(8,8)),
            actor.Npc.Position, 1, EnemyKnockbackStrength.Normal, []), "Tingle yield fixture requires the actual balloon hit.");
        for (int visit = 0; !actor.Grounded && visit < 120; visit++) StepGameplayUpdates(1, Vector2.Zero);
        FailIf(!actor.Grounded, "Tingle yield fixture failed to admit grounded handler.");

        // Stage the source callscript after the separately proved real chart
        // route. Both engines independently execute every following opcode,
        // including the native var3f write and wait loop, return, and two
        // distinct updates of the unchecked D1 companion writes.
        const int callPc = 0x7e26;
        var data = new TingleDatabase();
        int index = data.Commands.ToList().FindIndex(command => command.Source.SourceLine == 9021);
        FailIf(data.ScriptCursor(index) != callPc, "Tingle chart callscript address changed in the pinned US source.");
        var owner = _roomEvents.Get<TingleEvent>();
        owner.Runner.Start(data.Commands, index);
        actor.NativeScriptState[0x46] = actor.NativeScriptState[0x47] = actor.NativeScriptState[0x7f] = 0;
        var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0, 24, 112);
        native.InitializeLinkGameplay();
        int at = 0xd040 + _entities.InteractionSlot(actor) * 256;
        native[at] = 1; native[at+1] = 0xc8;
        native[at+11] = (byte)actor.Npc.Position.Y; native[at+13] = (byte)actor.Npc.Position.X;
        native.AdvanceInteractions();
        native[at+4] = 4;
        native.Word(at+0x18, callPc);
        native[at+6] = native[at+7] = native[at+0x3f] = 0;
        foreach (int address in new[] { 0xd103, 0xd104, 0xcc8a, 0xcc8b })
            native[address] = _runtimeState.ReadWramByte(address);

        int visits = 0;
        bool sawSignal = false, sawWait = false, sawCompanionVar03 = false, sawCompanionState = false;
        while (visits++ < 250)
        {
            native[0xcc00] = (byte)_entities.FrameCounter;
            native.AdvanceInteractions();
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
            int cursor = native.Word(at+0x18);
            FailIf(owner.NativeScriptCursor != cursor || actor.NativeScriptState.Word(0x58) != cursor ||
                owner.Counter != native[at+6] || actor.NativeScriptState[0x7f] != native[at+0x3f] ||
                actor.NativeScriptState.Word(0x75) != native.Word(at+0x35) ||
                _runtimeState.ReadWramByte(0xd103) != native[0xd103] ||
                _runtimeState.ReadWramByte(0xd104) != native[0xd104] ||
                _runtimeState.ReadField("wDisabledObjects") != native[0xcc8a] ||
                _dialogue.IsOpen != (native[0xcba0] != 0),
                $"Tingle source yield {visits}: PC ${owner.NativeScriptCursor:x4}/${cursor:x4}, counter {owner.Counter}/{native[at+6]}, var3f {actor.NativeScriptState[0x7f]}/{native[at+0x3f]} or companion writes differ.");
            sawSignal |= native[at+0x3f] == 1;
            sawWait |= native[at+6] == 60;
            sawCompanionVar03 |= native[0xd103] == 2 && native[0xd104] != 0x0a;
            sawCompanionState |= native[0xd104] == 0x0a;
            if (_dialogue.IsOpen) { _dialogue.Close(); native[0xcba0] = 0; }
            if (cursor == 0x7dfe) break;
        }
        FailIf(visits >= 250 || !sawSignal || !sawWait || !sawCompanionVar03 || !sawCompanionState,
            "Tingle source script must complete Kooloo, return, wait60 and both companion writes.");
        ReinitializeGameplayForValidation();
    }

}
