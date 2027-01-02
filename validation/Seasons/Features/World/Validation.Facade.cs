namespace Oracles;

public sealed partial class ValidationRoot
{
    private async System.Threading.Tasks.Task ValidateSeasonsFacadeBombDefeat()
    {
        await CheckFacadeBombDefeat(4,0x21,miniboss:true);
        await CheckFacadeBombDefeat(5,0x93,miniboss:false);
    }

    private async System.Threading.Tasks.Task CheckFacadeBombDefeat(int group,int room,bool miniboss)
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.Inventory.GiveTreasure(TreasureId.Bombs, 0x10);
            session.Inventory.EquipA(TreasureId.Bombs);
            session.DebugTravel(group, room);
            var facade = session.Entities.Entities<FacadeCharacter>().Single();
            session.Link.WarpTo(new(120, 112));
            app.Step(1, Vector2.Zero); // admit the original state-zero properties.
            FailIf(facade.Health == 0, "Facade must initialize before the bomb-defeat route.");
            for (int attempt = 0; attempt < 10 && facade.Health > 0; attempt++)
            {
                for (int tick = 0; tick < 900 && !(facade.State == 10 && facade.Counter >= 108); tick++)
                    app.Step(1, Vector2.Zero);
                FailIf(facade.State != 10, "Link must trigger Facade's rumble before placing a bomb.");
                session.Inventory.RefillHealth();
                session.Link.WarpTo(new(120, 92));
                session.Link.Face(Vector2I.Up);
                app.Step(1, Vector2.Zero, held: ["attack"], pressed: ["attack"]);
                app.Step(30, Vector2.Zero);
                FailIf(!session.Link.IsCarryingObject, $"Bomb {attempt + 1}: Link {session.Link.Position}, HP {session.Inventory.HealthQuarters}, Facade HP {facade.Health}, bombs {session.Inventory.Bombs:x2}, active {session.Entities.ActiveBombCount}, disabled {session.DisabledObjects:x2}, room {session.RoomId:x2}.");
                app.Step(1, Vector2.Zero, held: ["attack"], pressed: ["attack"]);
                app.Step(35, Vector2.Down);
                if (attempt == 0 && miniboss) await CaptureSeasonsOpeningScreen("snakes-remains-facade", root.GetViewport());
                app.Step(100, Vector2.Zero);
            }
            FailIf(facade.Health != 0, $"${group:x1}:${room:x2} bombs must defeat Facade. {facade.Health} health remaining.");
            if(!miniboss)
            {
                for(int tick=0;tick<600&&!session.Save.HasRoomFlag(group,room,0x40);tick++)app.Step(1,Vector2.Zero);
                FailIf(session.Entities.RoomEnemyCount!=0||!session.Save.HasRoomFlag(group,room,0x40)||
                    session.Entities.Entities<FacadeCharacter>().Count!=0||session.Entities.EntityAdapters<MinibossPortalRoomEntity>().Any(),
                    "Onox Castle's ordinary Facade must clear the gauntlet without spawning a miniboss portal.");
                return;
            }
            for (int tick = 0; tick < 600 && !session.Save.HasRoomFlag(4, 0x21, 0x80); tick++) app.Step(1, Vector2.Zero);
            app.Step(28, Vector2.Zero); // the reward script waits before spawning the portal.
            FailIf(!session.Save.HasRoomFlag(4, 0x21, 0x80) || session.Entities.RoomEnemyCount != 0 ||
                session.Entities.Entities<FacadeCharacter>().Count != 0 ||
                session.Entities.EntityAdapters<MinibossPortalRoomEntity>().Count() != 1,
                "The miniboss death and reward must remove Facade, count the explosion and open one portal.");
            void WalkIntoPortal(int destination)
            {
                var portal = session.Entities.EntityAdapters<MinibossPortalRoomEntity>().Single().Node;
                session.Link.WarpTo(portal.Position + new Vector2(0, 20));
                app.Step(2, Vector2.Zero);
                for (int tick = 0; tick < 200 && session.RoomId != destination; tick++) app.Step(1, Vector2.Up);
                FailIf(session.RoomId != destination, $"The miniboss portal must deliver Link to $4:${destination:x2}. Got $4:${session.RoomId:x2} at {session.Link.Position}.");
                app.Step(150, Vector2.Zero);
            }
            WalkIntoPortal(0x39);
            if (session.Dialogue.IsOpen) session.Dialogue.Close();
            WalkIntoPortal(0x21);
            FailIf(session.Entities.Entities<FacadeCharacter>().Count != 0 ||
                !session.Entities.EntityAdapters<MinibossPortalRoomEntity>().Any(),
                "A cleared $4:21 must keep its portal and omit the before-event enemy on re-entry.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsFacadeAttacksRom()
    {
        var graphics = new LinkCollisionRom(game: OracleGame.Seasons);
        graphics.Call(0x04e7, bank: 0, accumulator: 0x0f); // standard OBJ palettes.
        // objectGfxHeaderTable[$8a]: decompress spr_facade at tile base zero for comparison.
        graphics.Call(0x064e, speed: 31, angle: 0xea, bank: 0, objectPage: 0x80,
            objectOffset: 0, dataAddress: 0x68cf, restoresBank: false);
        var poses = new HashSet<int>();
        for (int attack = 0; attack < 3; attack++)
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var session = root._seasonsGameplay!;
                var entities = session.Entities;
                var app = new ApplicationValidationFixture(root);
                session.DebugTravel(4, 0x21);
                if (attack == 1)
                {
                    // Labelled source-handler fixture: visit PART $2e state
                    // zero, then its actual two animParameter layout writes.
                    var layoutOnlyFixture = session.Rooms.GetRoom(4, 0x21);
                    var point = Enumerable.Range(0, layoutOnlyFixture.WidthInTiles * layoutOnlyFixture.HeightInTiles)
                        .Select(i => new Vector2((i % layoutOnlyFixture.WidthInTiles) * 16 + 8,
                            (i / layoutOnlyFixture.WidthInTiles) * 16 + 8))
                        .First(pos => layoutOnlyFixture.GetTerrainInfo(pos).Collision == 0 &&
                            layoutOnlyFixture.GetMetatile(pos) != 0xf3);
                    int packed = layoutOnlyFixture.GetPackedPosition(point);
                    byte initialTile = layoutOnlyFixture.GetMetatile(point);
                    byte[] displayed = BackgroundMetatile(layoutOnlyFixture, packed);
                    var reference = new BraceletRom(layoutOnlyFixture, point, ObjectDirection.Down, 0xff, game: OracleGame.Seasons);
                    const int part = 0xd0c0;
                    reference[part] = 1; reference[part + 1] = 0x2e;
                    reference[part + 0x0b] = (byte)point.Y; reference[part + 0x0d] = (byte)point.X;
                    reference.AdvanceParts();
                    FailIf(reference[part] == 0 || reference[part + 4] != 1,
                        "Facade hole fixture must initialize the native PART $2e on the selected floor.");
                    foreach (byte parameter in new byte[] { 1, 2 })
                    {
                        reference[part + 0x21] = parameter;
                        reference.AdvanceParts();
                        byte sourceTile = reference[0xcf00 + packed];
                        layoutOnlyFixture.SetLayoutTileOnly(point, sourceTile, 0);
                        FailIf(sourceTile != (parameter == 1 ? 0xf3 : initialTile) ||
                            layoutOnlyFixture.GetMetatile(point) != sourceTile ||
                            layoutOnlyFixture.GetTerrainInfo(point).Collision != reference[0xce00 + packed] ||
                            !BackgroundMetatile(layoutOnlyFixture, packed).SequenceEqual(displayed),
                            "Facade native direct-layout operation must preserve collision and rendered tiles.");
                    }
                }
                session.Link.WarpTo(new(120, 120));
                session.Link.BeginCutsceneControl();
                session.Transitions.ResetCamera();
                entities.DisableLinkCollisionsAndMenu();
                var facade = entities.Entities<FacadeCharacter>().Single();
                int at = 0xd080 + entities.EnemySlots.OccupiedSlots().Single(slot => slot.Entity.Node == facade).Index * 256;
                var native = SharedNativeEnemyReference(session.Rooms, session.Link, SeasonsEnemyId.Facade);
                native.LoadDungeon(2);
                native.RevealCameraOrigin();
                native[at] = 0x11;
                native[at + 1] = SeasonsEnemyId.Facade;
                native[at + 11] = (byte)facade.Position.Y;
                native[at + 13] = (byte)facade.Position.X;
                FailIf(facade.Health != native[at + 0x29] || facade.Animation.RemainingUpdates != native[at + 0x20],
                    "Facade allocation must leave health and animation unset until the first enemy visit.");
                native.SetNativeByte(session.Memory.FieldAddress("wScrollMode"), 1);
                native.SetNativeByte(session.Memory.FieldAddress("wNumEnemies"), 1);
                native[0xcc0b] = 0x85;
                var initial = entities.Random.CaptureState();
                native[0xff94] = initial.Rng1;
                native[0xff95] = initial.Rng2;
                int frame = session.Save.ReadField("wPlaytimeCounter");
                bool sawAttack = false;
                int children = 0;
                for (int tick = 0; tick < 600; tick++)
                {
                    if (native[at + 4] == 9 && native[at + 6] == 1)
                    {
                        // stage one branch selection. Both streams then advance independently through the shake and attack.
                        byte low = (byte)(0x34 + attack);
                        const byte high = 0x10;
                        entities.Random.RestoreState(entities.Random.CaptureState() with { Rng1 = low, Rng2 = high });
                        native[0xff94] = low;
                        native[0xff95] = high;
                    }
                    app.Step(1, Vector2.Zero);
                    native.AdvanceEnemies(frame + tick + 1);
                    native.AdvanceParts();
                    native.AdvanceScreenShake();
                    if (facade.Visible && poses.Add(native.Word(at + 0x1e)))
                        CompareSeasonsInteractionPixels(native, graphics, facade.CurrentAnimationTexture,
                            facade.Animation.CurrentOffset, at, $"Facade attack {attack}, update {tick}", tileBase: 0);
                    FailIf(facade.State != native[at + 4] || facade.Substate != native[at + 5] ||
                        facade.Counter != native[at + 6] || facade.Attack != native[at + 3] ||
                        facade.BeetleCount != native[at + 0x30] || facade.Health != native[at + 0x29] ||
                        facade.Animation.RemainingUpdates != native[at + 0x20] || facade.AnimationParameter != native[at + 0x21],
                        $"Facade attack {attack}, update {tick}: state {facade.State}/{native[at + 4]}, substate {facade.Substate}/{native[at + 5]}, counter {facade.Counter}/{native[at + 6]}, attack {facade.Attack}/{native[at + 3]}, beetles {facade.BeetleCount}/{native[at + 0x30]}, HP {facade.Health}/{native[at + 0x29]}, animation {facade.Animation.RemainingUpdates}/{native[at + 0x20]}, parameter {facade.AnimationParameter}/{native[at + 0x21]}.");
                    sawAttack |= facade.State == 11;
                    int count = attack switch
                    {
                        0 => entities.Entities<BeetleCharacter>().Count,
                        1 => entities.Entities<FacadeHoleRoomEntity>().Count,
                        _ => entities.Entities<VolcanoRock>().Count
                    };
                    int first = attack == 0 ? 0xd080 : 0xd0c0;
                    int id = attack == 0 ? 0x51 : attack == 1 ? 0x2e : 0x11;
                    int retailCount = Enumerable.Range(0, 16).Count(i => native[first + i * 256] != 0 &&
                        native[first + i * 256 + 1] == id);
                    foreach (var (entity, index) in entities.PartSlots.OccupiedSlots())
                    {
                        if (entity.Node is VolcanoRock rock)
                        {
                            int part = 0xd0c0 + index * 256;
                            Vector2 expected = new(native[part + 13], native[part + 11]);
                            FailIf(native[part + 1] != 0x11 || rock.State != native[part + 4] || rock.Position != expected,
                                $"Facade rock {index} update {tick}: XY {rock.Position}/{expected}, state {rock.State}/{native[part + 4]}.");
                        }
                        if (entity.Node is not FacadeHoleRoomEntity hole) continue;
                        int addr = first + index * 256;
                        var xy = new Vector2(native[addr + 13], native[addr + 11]);
                        int pos = session.Room.GetPackedPosition(hole.Position);
                        byte nativeTile = native[0xcf00 + pos];
                        FailIf(native[addr] == 0 || hole.Position != xy || session.Room.GetMetatile(hole.Position) != nativeTile ||
                            session.Room.GetTerrainInfo(hole.Position).Collision != native[0xce00 + pos],
                            $"Facade hole {index} update {tick}: {hole.Position}/{xy}, layout[{pos:x2}] {session.Room.GetMetatile(hole.Position):x2}/{native[0xcf00 + pos]:x2}, native state {native[addr + 4]}, parameter {native[addr + 0x21]:x2}, target {session.Link.Position}.");
                    }
                    FailIf(count != retailCount, $"Facade attack {attack}, update {tick}: child count {count}/{retailCount}.");
                    children = Math.Max(children, count);
                    if (sawAttack && facade.State == 9) break;
                }
                FailIf(facade.State != 9 || !sawAttack || children == 0,
                    $"Facade must finish attack {attack} with at least one successful child allocation.");
            }
            finally { root.Free(); }
        }
        FailIf(poses.Count != 11, $"Expected all eleven Facade OAM poses; compared {poses.Count}.");
    }
}
