namespace Oracles;

public sealed partial class ValidationRoot
{
    private async System.Threading.Tasks.Task ValidateSeasonsHollyShovel()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var link = session.Link;
            var disk = root.FileSlotSnapshot(0, OracleGame.Seasons);
            var door = new LinkCollisionRom(game: OracleGame.Seasons);
            for (byte season = 0; season < 4; season++)
            {
                session.LoadRoom(0x7f, season);
                door[0xcc49] = 0; door[0xcc4c] = 0x7f; door[0xcc4e] = season;
                door[0xcf47] = 0xa9;
                door.Call(0x60ab, bank: 4); // applyRoomSpecificTileChanges
                FailIf(session.Room.GetPackedStorageMetatile(0x47) != door[0xcf47],
                    $"Holly's front door tile at $0:7f:$47 differs from the ROM in season {season}.");
            }
            link.WarpTo(new(0x78, 0x18));
            app.Step(2, Vector2.Zero);
            void WalkThrough(Vector2 direction, int group, int room)
            {
                for (int i = 0; i < 120 && !session.Transitions.IsTransitioning; i++) app.Step(1, direction);
                app.Step(360, Vector2.Zero);
                FailIf(session.Rooms.ActiveGroup != group || session.RoomId != room || session.Transitions.IsTransitioning,
                    $"Holly route expected ${group}:${room:x2}, got ${session.Rooms.ActiveGroup}:${session.RoomId:x2} at {link.Position}.");
            }
            void CheckSnow(int expected)
            {
                var native = new BraceletRom(session.Room, link.Position, 2, 0xff, game: OracleGame.Seasons);
                native[0xcd00] = 1; native[0xd140] = 1; native[0xd141] = 0x70; native[0xd142] = 1;
                native.AdvanceInteractions(0);
                bool flag = (native.ReadNativeByte(0xc6ce) & 0x20) != 0;
                FailIf(session.Room.Layout.AsSpan().Count((byte)0xd9) != expected || flag != (expected != 4) ||
                    session.Save.HasGlobalFlag(SeasonsGlobalFlag.AllHollysSnowShovelled) != flag,
                    $"Holly's winter walkway with {expected} piles must match the clean US flag $25.");
            }
            void Talk(int text)
            {
                var holly = session.Entities.EntityAdapters<SeasonsTalkNpcRoomEntity>().Single(actor => actor.Npc.Record.Id == 0x70);
                link.WarpTo(holly.Npc.Position + Vector2.Down * 15);
                link.Face(Vector2I.Up);
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                for (int i = 0; i < 10 && !session.Dialogue.IsOpen; i++) app.Step(1, Vector2.Zero);
                FailIf(!session.Dialogue.IsOpen || session.Dialogue.SourceTextId != text,
                    $"Holly expected TX_{text:x4}, got {session.Dialogue.SourceTextId:x4}, open={session.Dialogue.IsOpen}, object mask=${session.DisabledObjects:x2}, button={holly.Npc.ScriptButtonSensitive}.");
            }
            CheckSnow(4);
            WalkThrough(Vector2.Down, 3, 0xa3);
            Talk(0x2c00);
            FailIf(session.Inventory.HasTreasure(TreasureId.Shovel), "Holly grants the Shovel after TX_2c00 closes.");
            session.Dialogue.Close();
            for (int i = 0; i < 120 && !session.Dialogue.IsOpen; i++) app.Step(1, Vector2.Zero);
            FailIf(session.Dialogue.SourceTextId != 0x0025 || !session.Inventory.HasTreasure(TreasureId.Shovel) ||
                !session.Save.HasRoomFlag(3, 0xa3, 0x20), "Holly's Shovel pickup must publish TX_0025 and room flag $20.");
            for (int i = 0; i < 180 && !session.Dialogue.IsPageComplete; i++) app.Step(1, Vector2.Zero);
            FailIf(!session.Dialogue.IsPageComplete, "The Shovel pickup text must reach a readable page.");
            await CaptureSeasonsOpeningScreen("holly-shovel", root.GetViewport());
            session.Dialogue.Close();
            app.Step(60, Vector2.Zero);
            Talk(0x2c01);
            session.Dialogue.Close();
            app.Step(10, Vector2.Zero);
            link.WarpTo(new(0x50, 0x68));
            WalkThrough(Vector2.Down, 0, 0x7f);
            CheckSnow(4);
            session.Inventory.EquipB(TreasureId.Shovel);
            link.WarpTo(new(0x74, 0x54));
            link.Face(Vector2I.Left);
            app.Step(1, Vector2.Zero, ["item"], ["item"]);
            app.Step(30, Vector2.Zero);
            CheckSnow(3);
            link.WarpTo(new(0x78, 0x54));
            WalkThrough(Vector2.Up, 3, 0xa3);
            FailIf(session.Memory.ReadField("wWarpDestPos") == 4, "The front door has a distinct Holly script entry.");
            Talk(0x2c02);
            FailIf(!root.FileSlotSnapshot(0, OracleGame.Seasons).SequenceEqual(disk), "Holly's quest must wait for an explicit save.");
        }
        finally { root.Free(); }
    }
}
