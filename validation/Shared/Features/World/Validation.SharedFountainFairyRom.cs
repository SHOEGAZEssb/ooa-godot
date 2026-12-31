namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedFountainFairyRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                CheckFountainFairy(root, game, batched, full: false);
                CheckFountainFairy(root, game, batched, full: true);
            });
    }

    private static void CheckFountainFairy(FrontendValidationRoot root, OracleGame game, bool batched, bool full)
    {
        const int enemy = 0xd080, puff = 0xd240, firstPart = 0xd0c0, stride = 0x100;
        const int textActive = 0xcba0, textIndex = 0xcba2;
        bool ages = game == OracleGame.Ages;
        int group = ages ? 2 : 0, room = ages ? 0xdf : 0x8b;
        int health = ages ? 0xc6aa : 0xc6a2, obtained = ages ? 0xc69f : 0xc697;
        int maturity = ages ? 0xc65f : 0xc65c, music = ages ? 0xcc35 : 0xcc51;
        var app = new ApplicationValidationFixture(root);
        var link = root._scene.Player;
        var dialogue = root._scene.Dialogue;
        var entities = root._entities;
        var memory = entities.RuntimeState;
        var inventory = link.Inventory;
        var save = root._saveData;
        string context = $"{game} ${group}:${room:x2} ENEMY $38:$00 full={full} batched={batched}";
        if (ages) root.LoadDebugRoom(group, room);
        else root._seasonsGameplay!.LoadRoom(room, 0);
        inventory.SetScriptedHealth(inventory.MaxHealthQuarters - (full ? 0 : 4));
        root._statusBar.SynchronizeHealth();
        // Seasons has a solid south wall. Approach from the west along row $05.
        int approach = ages ? 0x40 : 0x10;
        link.WarpTo(ages ? new(80, 112) : new(44, 88));
        link.Face(ages ? Vector2I.Up : Vector2I.Right);
        FailIf(link.World.Collides(link.Position), $"{context}: approach starts on solid terrain.");
        var rom = SharedNativeEnemyReference(root._rooms, link, 0x38);
        rom[0xcbca] = 0;
        rom[0xd008] = (byte)(ages ? 0 : 1);
        rom[0xd009] = (byte)(ages ? 0 : 8);
        rom.InitializeWalkingAnimation();
        rom.InitializeHud(inventory.HealthQuarters, inventory.Rupees);
        if (ages) rom[0xcc05] = 2; // objectLoading.s: permit obj_Pointer at the staged parser entry.
        rom.ParseObjectAddress(NativeObjectStreamDatabase.For(root._rooms.AssetRoot).Root(group, room));
        rom[0xcd00] = 1;
        FailIf(entities.EnemySlots.Resolve(0) is not FountainFairyRoomEntity ||
            rom[enemy + 1] != 0x38 || rom[enemy + 2] != 0 || rom[enemy + 11] != 56 || rom[enemy + 13] != 80,
            $"{context}: expected first slot $38:$00 at (80,56), got {entities.EnemySlots.Resolve(0)?.GetType().Name} " +
            $"and ROM ${rom[enemy+1]:x2}:${rom[enemy+2]:x2} at ({rom[enemy+13]},{rom[enemy+11]}).");
        var fairy = entities.Entities<FountainFairyRoomEntity>().Single();
        var animation = SomariaPrivate<EnemyAnimationPlayer>(fairy, "_animation");
        var poses = new HashSet<int>();
        // load each ROM's palette and fairy sheet at tile zero for independent OAM decoding.
        var graphics = new LinkCollisionRom(game: game);
        graphics.Call(ages ? 0x050b : 0x04e7, bank: 0, accumulator: 0x0f);
        graphics.Call(ages ? 0x0672 : 0x064e, speed: 31, angle: ages ? 0x6a : 0xa9,
            bank: 0, objectPage: 0x80, objectOffset: 0, dataAddress: ages ? 0x601b : 0x56bc, restoresBank: false);
        if (full) FillClinkSlots(entities, rom.ReadNativeByte, rom.SetNativeByte);
        int tick = 0, start = save.ReadField("wPlaytimeCounter"), peak = 0, before = save.GashaMaturity;
        int draws = entities.Random.Calls, nativeDraws = rom.RandomCalls;
        bool checkedHeart = false;
        var sounds = new List<int>();
        entities.SoundRequested += sounds.Add;
        try
        {
            Step(40);
            FailIf(fairy.State != 3 || poses.Count != 2, $"{context}: failed to appear and animate after the puff.");
            for (int i = 0; i < 20 && !dialogue.IsOpen; i++) Step(1, approach);
            FailIf(!dialogue.IsOpen || dialogue.SourceTextId != (full ? 0x4105 : 0x4100) ||
                !link.CutsceneControlled || link.World.Collides(link.Position),
                $"{context}: failed to start dialogue on foot at {link.Position}.");
            Step(3);
            // stage dismissal after verifying both dispatchers stayed frozen during text.
            dialogue.Close();
            rom[textActive] = 0;
            Step(full ? 90 : 360);
            FailIf(!fairy.Finished || link.CutsceneControlled || peak != (full ? 0 : 8) ||
                inventory.HealthQuarters != inventory.MaxHealthQuarters || save.GashaMaturity - before != (full ? 0 : 0x40),
                $"{context}: incomplete release, heart sequence or refill credit.");
        }
        finally { entities.SoundRequested -= sounds.Add; }

        void Step(int count, int keys = 0) => app.Step(count, keys == 0 ? Vector2.Zero : ages ? Vector2.Up : Vector2.Right,
            batched: batched, afterUpdate: () =>
        {
            int frame = (start + ++tick) & 0xff;
            rom.UpdateCombatFrame(frame, keys, interactions: true);
            rom.UpdateHud(frame);
            string at = $"{context} update {tick}";
            FailIf(entities.FrameCounter != frame, $"{at}: frame {entities.FrameCounter}/{frame}.");
            bool alive = rom[enemy] != 0;
            FailIf(entities.Random.Calls - draws != rom.RandomCalls - nativeDraws,
                $"{at}: RNG draws {entities.Random.Calls - draws}/{rom.RandomCalls - nativeDraws}.");
            FailIf(entities.RoomEnemyCount != rom[0xcdd1],
                $"{at}: wNumEnemies {entities.RoomEnemyCount}/{rom[0xcdd1]}.");
            FailIf(entities.EnemySlots.IsReserved(0) != alive || fairy.Finished == alive ||
                alive && (fairy.State != rom[enemy + 4] || fairy.Height != (sbyte)rom[enemy + 15] ||
                fairy.Position != new Vector2(rom[enemy + 13], rom[enemy + 11]) ||
                fairy.Visible != ((rom[enemy + 0x1a] & 0x80) != 0)),
                $"{at}: state {fairy.State}/{rom[enemy+4]}, Z {fairy.Height}/{(sbyte)rom[enemy+15]}, visible {fairy.Visible}/${rom[enemy+0x1a]:x2}.");
            if (alive && fairy.Visible && poses.Add(animation.FrameIndex))
                CompareObjectPixels(game, rom, graphics, animation.CurrentTexture, animation.CurrentOffset, enemy, at, tileBase: 0);
            var effect = entities.Entities<StationaryDebrisEffect>().SingleOrDefault();
            FailIf((effect != null) != (rom[puff] != 0 && rom[puff + 1] == 5) ||
                effect != null && (rom[puff + 2] != 2 || effect.Position != new Vector2(rom[puff+13], rom[puff+11]) ||
                effect.ZHigh != (sbyte)rom[puff+15]), $"{at}: INTERAC $05:$02 admission or XYZ differs.");
            int text = rom[textActive] == 0 ? 0 : rom.Word(textIndex) - 0x400;
            FailIf((dialogue.IsOpen ? dialogue.SourceTextId : 0) != text ||
                memory.ReadField("wMenuDisabled") != rom[0xcc02] || memory.ReadField("wDisabledObjects") != rom[0xcc8a] ||
                link.CutsceneControlled != (rom[0xcc02] != 0),
                $"{at}: TX_{dialogue.SourceTextId:x4}/TX_{text:x4}, Link/menu gates differ at {link.Position} vs {rom[0xd00d]},{rom[0xd00b]}.");
            if (link.CutsceneControlled)
            {
                var physical = TasObjectSlots.Capture(root._gameplaySession!, link, true).Slots["special"][0];
                foreach (var (field, offset) in new (string, int)[] { ("id", 1), ("subid", 2), ("state", 4), ("substate", 5) })
                    FailIf(!physical.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom[0xd000+offset],
                        $"{at}: frozen normal Link {field} differs.");
            }
            int nativeMaturity = rom.ReadNativeByte(maturity) | rom.ReadNativeByte(maturity+1) << 8;
            FailIf(inventory.HealthQuarters != rom.ReadNativeByte(health) || entities.ReadDisplayedHealth() != rom[0xcbe4] ||
                save.GashaMaturity != nativeMaturity || inventory.HasTreasure(TreasureId.HeartRefill) != ((rom.ReadNativeByte(obtained) & 2) != 0),
                $"{at}: health {inventory.HealthQuarters}/{rom.ReadNativeByte(health)}, display {entities.ReadDisplayedHealth()}/{rom[0xcbe4]}, maturity {save.GashaMaturity}/{nativeMaturity}.");
            peak = Math.Max(peak, fairy.HeartCount);
            FailIf(fairy.HeartCount != rom[enemy + 0x31], $"{at}: PART $30 count {fairy.HeartCount}/{rom[enemy + 0x31]}.");
            for (int slot = 0; slot < 8; slot++)
            {
                int part = firstPart + slot * stride;
                var heart = entities.PartSlots.Resolve(slot) as FountainFairyHeartRoomEntity;
                FailIf((heart != null) != (rom[part] != 0 && rom[part + 1] == 0x30) ||
                    heart != null && (heart.Angle != rom[part+9] || heart.Position != new Vector2(rom[part+13],rom[part+11])),
                    $"{at}: PART $30 slot {slot} orbit or lifetime differs.");
                if (heart != null && !checkedHeart)
                {
                    var items = new LinkCollisionRom(game: game);
                    items.Call(ages ? 0x050b : 0x04e7, bank: 0, accumulator: 0x0f);
                    items.Call(ages ? 0x0672 : 0x064e, speed: 31, angle: ages ? 0x69 : 0x67,
                        bank: 0, objectPage: 0x80, objectOffset: 0, dataAddress: ages ? 0x42c1 : 0x7f69, restoresBank: false);
                    var pose = SomariaPrivate<EnemyAnimationPlayer>(heart, "_animation");
                    CompareObjectPixels(game, rom, items, pose.CurrentTexture, pose.CurrentOffset, part, at, tileBase: 2);
                    checkedHeart = true;
                }
            }
            FailIf(rom.ReadNativeByte(music) == 0x0f && root._sound.NativeActiveMusic != 0x0f ||
                !sounds.SequenceEqual(rom.Sounds.Where(id => id is 0x98 or 0x8c or 0x91)),
                $"{at}: active music or cues {string.Join(',',sounds)}/{string.Join(',',rom.Sounds)}.");
            sounds.Clear();
            rom.ClearSounds();
        });
    }
}
