namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsFamily()
    {
        // warpSource7623: both doors in Horon Village lead to group 3.
        ValidateSeasonsInteriorDoorway(0xf6, 0x92, 0x24);
        ValidateSeasonsInteriorDoorway(0xf6, 0x93, 0x26);
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            void Step(int count = 1) => app.Step(count, Vector2.Zero);
            void Tap(string action) => app.Step(1, Vector2.Zero, [action], [action]);
            void Enter(int room)
            {
                s.DebugTravel(3, room);
                s.Link.WarpTo(new(80, 101));
                Step(4);
            }
            void ExpectText(int id)
            {
                for (int i = 0; i < 10 && !s.Dialogue.IsOpen; i++) Step();
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != id,
                    $"Seasons family expected TX_{id:x4}, saw TX_{s.Dialogue.SourceTextId:x4}, open={s.Dialogue.IsOpen}, Link {s.Link.Position}.");
            }
            void Talk(FamilyActorRoomEntity actor, int id)
            {
                s.Link.SetScriptedPosition(actor.Npc.Position + Vector2.Down * 14);
                s.Link.Face(Vector2I.Up);
                Tap("attack");
                ExpectText(id);
            }
            FamilyActorRoomEntity Actor(int id) => s.Entities.EntityAdapters<FamilyActorRoomEntity>()
                .Single(slot => slot.Npc.Record.Id == id);
            var save = s.Save;
            var disk = root.FileSlotSnapshot(0, OracleGame.Seasons);
            Enter(0x92);
            var bipin = Actor(0x28);
            var start = bipin.Npc.Position;
            Step(2);
            FailIf(bipin.Npc.Position.X != start.X - 2, "Bipin $28:$00 must run left one pixel per update.");
            Talk(bipin, 0x4300);
            s.Dialogue.Close();
            Step(3);
            var blossom = Actor(0x2b);
            Talk(blossom, 0x4400);
            s.Dialogue.Close();
            Step(44);
            var menu = s.Menus!.KidName;
            FailIf(!menu.IsActive || menu.Screen is null || blossom.Script!.Counter != 30,
                "Blossom must open MENU_KIDNAME and suspend her 30-update wait.");
            Tap("attack");
            Step();
            Tap("inventory");
            Step();
            Tap("inventory");
            Step(23);
            FailIf(menu.IsActive || save.ChildName != "A" || save.ChildNamed,
                $"Expected a pending name after MENU_KIDNAME, saw '{save.ChildName}', menu={menu.IsActive}.");
            Step(29);
            FailIf(s.Dialogue.IsOpen || blossom.Script!.Counter != 1, "Blossom must wait 30 updates after closing the keyboard.");
            Step();
            ExpectText(0x4407);
            FailIf(!PlainWords(s.Dialogue.CurrentMessage).Contains("him A?", StringComparison.Ordinal), "TX_4407 must substitute the name.");
            s.Dialogue.SubmitChoiceForValidation(0);
            Step(31);
            ExpectText(0x4408);
            FailIf(!save.ChildNamed || save.ReadField("wChildStatus") != 2 || save.ReadField("wNextChildStage") != 1,
                "Naming the baby A must commit status $02 and schedule stage $01.");
            s.Dialogue.Close();
            Step(2);
            Enter(0x92);
            Talk(Actor(0x2b), 0x4409);
            s.Dialogue.Close();
            Step(2);

            ValidateFamilyPlacementsRom(save, s.Entities, Enter, side =>
            {
                FailIf(s.Entities.EntityAdapters<SeasonsFamilySpawner>().Any(),
                    "The $ac spawner must release its slot after creating the family.");
                var decorations = s.Entities.EntityAdapters<SeasonsStaticDecoration>().ToArray();
                FailIf(decorations.Length != side * 2 || decorations.Any(actor =>
                    actor.ReadByte(0x5a) != 0x82 || actor.Npc.ZIndex != ObjectDrawPriority.BehindLinkZIndex ||
                    !actor.Npc.Visible || actor.BlocksLink(actor.Npc.Position)) ||
                    side == 1 && !decorations.Select(actor => actor.Npc.Position).SequenceEqual([new Vector2(104, 40), new Vector2(104, 56)]),
                    "The right house must keep both nonblocking $4c:$01 objects behind Link.");
            });

            SetFamilyEssences(save, 0x1f);
            save.WriteField("wChildStage", 3);
            save.WriteField("wNextChildStage", 4);
            save.WriteField("wChildStatus", 11);
            s.Memory.SetField("wSeedTreeRefilledBitset", 3);
            Enter(0x92);
            FailIf(save.ReadField("wChildStage") != 3 || (s.Memory.ReadField("wSeedTreeRefilledBitset") & 3) != 2,
                "Even a failed essence check must consume Seasons refill bit 0 and retain bit 1.");
            SetFamilyEssences(save, 0x3f);
            Enter(0x92);
            FailIf(save.ReadField("wChildStage") != 3, "Growth must wait for another refill.");
            s.Memory.SetField("wSeedTreeRefilledBitset", 3);
            Enter(0x92);
            FailIf(save.ReadField("wChildStage") != 4 || save.ReadField("wChildPersonality") != 0,
                "Six essences and status $0b must select the hyperactive child.");
            Talk(Actor(0x35), 0x4700);
            s.Dialogue.Close();
            Step(2);
            save.WriteField("wChildStage", 6);
            save.WriteField("wNextChildStage", 7);
            save.WriteField("wChildStatus", 26);
            s.Memory.SetField("wSeedTreeRefilledBitset", 1);
            Enter(0x93);
            FailIf(save.ReadField("wChildPersonality") != 2 || Actor(0x35).Npc.Record.Var03 != 0x0c,
                "The right house must select the stage 7 arborist after growth.");
            save.WriteField("wChildStage", 8);
            save.WriteField("wNextChildStage", 8);
            Enter(0x93);
            Talk(Actor(0x35), 0x4801);
            s.Dialogue.Close();
            Step(6);
            FailIf(s.Inventory.GashaSeeds != 1 || !s.Link.IsHoldingItemTwoHands ||
                (save.ReadField("wc6e2") & 0x20) != 0, "Stage 8 must hand the Gasha Seed to Link before recording the gift.");
            s.Dialogue.Close();
            Step(32);
            ExpectText(0x4802);
            FailIf((save.ReadField("wc6e2") & 0x20) == 0 || save.ReadField("wNextChildStage") != 9,
                "The arborist must record the gift and schedule stage 9.");
            s.Dialogue.Close();
            Step(31);
            Enter(0x93);
            Talk(Actor(0x35), 0x4803);
            s.Dialogue.Close();
            Step(3);
            FailIf(s.Inventory.GashaSeeds != 1, "The arborist must not grant a second seed on re-entry.");

            save.WriteField("wChildStage", 7);
            save.WriteField("wNextChildStage", 7);
            save.WriteField("wChildPersonality", 3);
            Enter(0x92);
            Step(32);
            FailIf(!s.Entities.EntityAdapters<FloatingMusicNoteRoomEntity>().Any(),
                "The stage 7 singer must spawn music notes from the Seasons pack.");
            save.SetGlobalFlag(0x28);
            s.Memory.SetField("wSeedTreeRefilledBitset", 1);
            Enter(0x93);
            FailIf(s.Entities.EntityAdapters<FamilyActorRoomEntity>().Any() ||
                s.Entities.EntityAdapters<SeasonsStaticDecoration>().Count() != 2 ||
                (s.Memory.ReadField("wSeedTreeRefilledBitset") & 1) == 0, "Finished games must skip the spawner before the refill check.");
            FailIf(!root.FileSlotSnapshot(0, OracleGame.Seasons).SequenceEqual(disk), "Family updates must leave the saved file untouched.");
        }
        finally { root.Free(); }
    }
}
