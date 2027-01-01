namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsUpgradeSecretRewards()
    {
        foreach (bool pirate in new[] { true, false })
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                var inventory = s.Inventory;
                var codes = LinkedGameNpcDatabase.For(SeasonsGameContent.AssetRoot);
                int secret = pirate ? 0x25 : 0x27;
                int group = pirate ? 1 : 5, room = pirate ? 0x8b : 0x0b;
                int flag = pirate ? 0x5f : 0x61;
                s.Save.SetGlobalFlag(0x28);
                s.Save.WriteField("wAnimalCompanion", SpecialObjectId.Ricky);
                s.Save.WriteField("wMaxBombs", 0x10);
                inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
                for (int seed = 0; seed < 5; seed++) inventory.GiveTreasure(TreasureId.EmberSeeds + seed, 0x99);
                inventory.TryConsumeSeedsFromScript(TreasureId.EmberSeeds, 1);
                s.Save.WriteField("wNumOreChunks", 0x78);
                s.Save.WriteField("wNumOreChunks", 0x07, 1);
                void Enter()
                {
                    EnterSeasonsNpcRoom(s, group, room);
                    app.Step(6, Vector2.Zero);
                }
                void Talk()
                {
                    var npc = s.Entities.EntityAdapters<NativeNpcRoomEntity>()
                        .Single(actor => !actor.Finished && actor.Npc.Record.Id == (pirate ? 0x40 : 0xd6));
                    s.Link.WarpTo(npc.Npc.Position + new Vector2(0, 15));
                    s.Link.Face(Vector2I.Up);
                    app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                }
                void Await(Func<bool> ready, string condition)
                {
                    for (int tick = 0; tick < 240 && !ready(); tick++) app.Step(1, Vector2.Zero);
                    FailIf(!ready(), $"Seasons secret ${secret:x2} never reached {condition} (text {s.Dialogue.SourceTextId:x4}).");
                }
                void Text(int id, int? choice = null)
                {
                    Await(() => s.Dialogue.IsOpen, $"TX_{id:x4}");
                    FailIf(s.Dialogue.SourceTextId != id, $"Expected TX_{id:x4}, got {s.Dialogue.SourceTextId:x4}.");
                    if (choice.HasValue) s.Dialogue.SubmitChoiceForValidation(choice.Value);
                    else s.Dialogue.Close();
                    app.Step(1, Vector2.Zero);
                }
                Enter();
                Talk();
                Text(pirate ? 0x3a2c : 0x4c40, 0);
                if (pirate) Text(0x3a2e);
                Await(() => s.Menus!.Lifecycle.IsOpenFor(s.SecretEntry), "MENU_SECRET");
                s.SecretEntry.Submit(codes.GenerateSecretValues(secret, s.Save));
                Await(() => !s.SecretEntry.IsActive, "secret menu close");
                Text(pirate ? 0x3a2f : 0x4c42);
                if (pirate) Text(0x3a31);
                FailIf(s.Save.HasGlobalFlag(flag) || s.Save.ReadField("wMaxBombs") != 0x10 || inventory.SeedSatchelLevel != 1,
                    "An upgrade was awarded with 778 Ore Chunks or a missing seed.");
                Enter();
                if (pirate) s.Save.WriteField("wNumOreChunks", 0x77);
                else inventory.RefillSeedSatchel();
                Talk();
                Text(pirate ? 0x3a2f : 0x4c43);
                Text(pirate ? 0x3a32 : 0x4c44);
                Await(() => s.Dialogue.IsOpen, "upgrade treasure text");
                var record = TreasureDatabase.For(SeasonsGameContent.AssetRoot).GetObject(pirate ? 0x61 : 0x62, 0);
                FailIf(DialogueBox.PlainText(s.Dialogue.CurrentMessage) != DialogueBox.PlainText(record.Message),
                    "The upgrade must display the imported treasure text.");
                s.Dialogue.Close();
                if (!pirate) Text(0x4c45);
                Await(() => s.Dialogue.IsOpen, "return secret");
                string returnSecret = DialogueBox.PlainText(codes.GenerateSecret(secret + 0x10, s.Save));
                FailIf(!s.Save.HasGlobalFlag(flag) || !s.Dialogue.CurrentMessage.Contains(returnSecret) ||
                    (pirate ? inventory.OreChunks != 777 || inventory.Bombs != 0x30 || inventory.MaxBombs != 0x30 :
                        inventory.SeedSatchelLevel != 2 || Enumerable.Range(0, 5).Any(i => s.Save.ReadField("wNumEmberSeeds", i) != 0x50)),
                    $"Secret ${secret:x2} TX_{s.Dialogue.SourceTextId:x4}: flag={s.Save.HasGlobalFlag(flag)}, ore={inventory.OreChunks}, " +
                    $"bombs={inventory.Bombs:x2}/{inventory.MaxBombs:x2}, satchel={inventory.SeedSatchelLevel}/{inventory.EmberSeeds:x2}, return='{returnSecret}', text='{s.Dialogue.CurrentMessage}'.");
                Text(pirate ? 0x3a33 : 0x4c46, pirate ? 0 : 1);
                Text(pirate ? 0x3a34 : 0x4c47);
                Enter();
                Talk();
                Text(pirate ? 0x3a33 : 0x4c46, pirate ? 0 : 1);
            }
            finally { root.Free(); }
        }
    }
}
