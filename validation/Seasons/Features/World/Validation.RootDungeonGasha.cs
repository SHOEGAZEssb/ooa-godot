namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsHerosCaveGasha()
    {
        foreach (bool batched in new[] { false, true })
        {
            var root = StartSeasonsAfterImpa(batched, persistSaveData: true);
            try
            {
                var session = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                // return visit after the enemies and pushblock have exposed the stairs in $4:07.
                session.Save.SetRoomFlag(4, 7, 0x80);
                session.DebugTravel(4, 7);
                session.Link.WarpTo(new(136, 120));
                root.SeedFileSlot(0, OracleSaveData.CreateStandardGame(OracleGame.Ages));
                byte[] agesFile = root.FileSlotSnapshot(0, OracleGame.Ages);
                int seeds = session.Inventory.GashaSeeds;
                void Walk(Vector2 direction, Func<bool> arrived)
                {
                    for (int tick = 0; tick < 320 && !arrived(); tick++)
                        app.Step(1, direction, batched: batched);
                    FailIf(!arrived(), $"Hero's Cave Gasha route: room ${session.Rooms.ActiveGroup:x1}:${session.RoomId:x2}, Link {session.Link.Position}, input {direction}, stair ${session.Room.Layout[0x79]:x2}.");
                }
                void Arrive() => Walk(Vector2.Zero, () => !session.Transitions.IsTransitioning);
                Walk(Vector2.Right, () => session.Rooms.ActiveGroup == 6);
                Arrive();
                FailIf(session.RoomId != 1 || !session.Link.World.SideScrolling ||
                    session.Entities.Entities<GroundTreasurePickup>().Single().Position != new Vector2(136, 72),
                    "The $4:07 stairs must reach the side-view $6:01 Gasha Seed at ($88,$48).");
                Walk(Vector2.Down, () => session.Link.Position.Y >= 120);
                Walk(Vector2.Right, () => session.Link.Position.X >= 104);
                Walk(Vector2.Up, () => session.Link.Position.Y <= 74);
                Walk(Vector2.Right, () => session.Inventory.GashaSeeds != seeds);
                app.Step(3, Vector2.Zero, batched: batched);
                FailIf(session.Inventory.GashaSeeds != seeds + 1 || !session.Save.HasRoomFlag(6, 1, 0x20) ||
                    !session.Link.IsHoldingItemTwoHands || session.Dialogue.SourceTextId != 0x004b,
                    "$6:01 GASHA_SEED_04 must grant one seed, present TX_004b and mark the canonical item flag.");
                session.Dialogue.Close();
                app.Step(80, Vector2.Zero, batched: batched);
                Walk(Vector2.Left, () => session.Link.Position.X <= 104);
                Walk(Vector2.Down, () => session.Link.Position.Y >= 120);
                Walk(Vector2.Left, () => session.Link.Position.X <= 40);
                Walk(Vector2.Up, () => session.Rooms.ActiveGroup == 4);
                Arrive();
                FailIf(session.RoomId != 7 || session.Link.CutsceneControlled, "The side-view ladder must return control in $4:07.");

                app.Step(1, Vector2.Zero, ["inventory", "map"], ["inventory", "map"]);
                Walk(Vector2.Zero, () => session.Menus!.Inventory.SaveMenuOpen);
                void Press(string action) => app.Step(1, Vector2.Zero, [action], [action]);
                Press("move_down"); Press("move_down"); Press("attack");
                app.Step(31, Vector2.Zero, batched: batched);
                FailIf(root._frontendIntro?.Stage != FrontendIntroStage.Title, "Save and Quit must return to the title.");
                root.Step(1, batched); root.Step(1, batched, "inventory"); root.Step(32, batched);
                root.Step(1, batched, "attack"); root.Step(1, batched);
                root.Step(1, batched, "attack"); root.Step(32, batched);
                session = root._seasonsGameplay!;
                FailIf(session.Inventory.GashaSeeds != seeds + 1 || !session.Save.HasRoomFlag(6, 1, 0x20) ||
                    !agesFile.SequenceEqual(root.FileSlotSnapshot(0, OracleGame.Ages)), "Reload must keep the Seasons reward in its own file slot.");
                session.DebugTravel(6, 1);
                app.Step(3, Vector2.Zero, batched: batched);
                FailIf(session.Entities.Entities<GroundTreasurePickup>().Count != 0, "The collected $6:01 seed must stay absent on re-entry.");
            }
            finally { root.Free(); }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsRootDungeonGasha()
    {
        foreach(bool batched in new[]{false,true})
        {
            var root=StartSeasonsAfterImpa(batched);
            try
            {
                var s=root._seasonsGameplay!;var app=new ApplicationValidationFixture(root);
                s.DebugTravel(4,0x0d);s.Link.WarpTo(new(232,88));
                FailIf(s.Collision.Collides(s.Link.Position),"The optional Gasha puzzle must start on its original east entrance floor.");
                void Walk(int packed)
                {
                    Vector2 target=new((packed&15)*16+8,(packed>>4)*16+8);
                    for(int tick=0;tick<220&&s.Link.Position!=target;tick++)
                    {
                        Vector2 input=s.Link.Position.X==target.X?new(0,Math.Sign(target.Y-s.Link.Position.Y)):new(Math.Sign(target.X-s.Link.Position.X),0);
                        app.Step(1,input,batched:batched);
                    }
                    FailIf(s.Link.Position!=target||s.Collision.Collides(s.Link.Position),$"The original Gasha maze must admit floor waypoint${packed:x2}: Link{s.Link.Position}, target{target}.");
                }
                void Push(int packed,Vector2 direction)
                {
                    for(int tick=0;tick<100&&s.Room.Layout[packed]==0x1c;tick++)app.Step(1,direction,batched:batched);
                    app.Step(24,Vector2.Zero,batched:batched);
                    FailIf(s.Room.Layout[packed]==0x1c,$"The Gasha maze's original ${packed:x2} block must accept the source push.");
                    Walk(packed);
                }
                Walk(0x5d);Walk(0x7d);Walk(0x79);Push(0x69,Vector2.Up);
                Walk(0x68);Push(0x67,Vector2.Left);
                Walk(0x57);Walk(0x55);Walk(0x75);Push(0x74,Vector2.Left);Push(0x84,Vector2.Down);
                Walk(0x82);Walk(0x62);Walk(0x61);Walk(0x51);
                Walk(0x21);app.Step(8,Vector2.Up,batched:batched);app.Step(2,Vector2.Zero,batched:batched);
                s.Link.Face(Vector2I.Up);int seeds=s.Inventory.GashaSeeds;
                app.Step(1,Vector2.Zero,held:["attack"],pressed:["attack"],batched:batched);app.Step(40,Vector2.Zero,batched:batched);
                FailIf(s.Room.Layout[0x11]!=0xf0||!s.Save.HasRoomFlag(4,0x0d,0x20)||s.Inventory.GashaSeeds!=seeds+1,
                    $"The four original pushes and north ladder must reach the $11 Gasha Seed chest, granting exactly one seed: Link{s.Link.Position}, tile${s.Room.Layout[0x11]:x2}, seeds{s.Inventory.GashaSeeds}/{seeds}, text{s.Dialogue.SourceTextId:x4}.");
                s.Dialogue.Close();app.Step(80,Vector2.Zero,batched:batched);
                app.Step(1,Vector2.Zero,held:["attack"],pressed:["attack"],batched:batched);app.Step(40,Vector2.Zero,batched:batched);
                FailIf(s.Dialogue.IsOpen||s.Inventory.GashaSeeds!=seeds+1,"Repeating the opened Gasha chest action must not grant another seed.");
                s.DebugTravel(4,0x0e);s.DebugTravel(4,0x0d);app.Step(3,Vector2.Zero,batched:batched);
                FailIf(s.Room.Layout[0x11]!=0xf0||s.Inventory.GashaSeeds!=seeds+1,"Gasha-room re-entry must retain the collected chest and reset its ordinary push blocks.");
            }
            finally {root.Free();}
        }
    }
}
