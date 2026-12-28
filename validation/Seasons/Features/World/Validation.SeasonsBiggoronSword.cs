namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsBiggoronSwordRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.DebugTravel(4, 4);
            session.Link.WarpTo(new(120, 88));
            app.Step(2, Vector2.Zero);
            // staged ownership. The file, room, inputs and all item updates use ordinary play.
            session.Inventory.GiveTreasure(TreasureId.BiggoronSword, 1);
            var sounds = root._sound.AttachPlayRequestAudit();
            foreach (bool primary in new[] { true, false })
            {
                session.Inventory.EquipA(primary ? TreasureId.BiggoronSword : 0);
                session.Inventory.EquipB(primary ? 0 : TreasureId.BiggoronSword);
                session.Link.Face(primary ? Vector2I.Right : Vector2I.Up);
                var rom = new BraceletRom(session.Room, session.Link.PrecisePosition, primary ? 1 : 0,
                    session.Inventory.ActiveRing, game: OracleGame.Seasons);
                rom.LoadSave(session.Save);
                var controller = session.Entities.Biggoron!;
                int soundStart = sounds.Requests.Count;
                string button = primary ? "attack" : "item";
                for (int tick = 0; tick < 36; tick++)
                {
                    bool press = tick is 0 or 5;
                    app.Step(1, Vector2.Zero, held: press ? [button] : [], pressed: press ? [button] : []);
                    rom.Update(held: press, pressed: press, primary: primary, item: TreasureId.BiggoronSword);
                    string context = $"Seasons ITEM$0c {button} update {tick}";
                    FailIf(controller.Active != (rom[0xd200] != 0) ||
                        (controller.Weapon is not null) != (rom[0xd600] != 0), context + " parent/weapon lifetime differs.");
                    if (!controller.Active) continue;
                    var parent = controller.Parent!;
                    var weapon = controller.Weapon!;
                    FailIf(rom[0xd201] != 0x0c || parent.Mode != rom[0xd230] || parent.Parameter != rom[0xd221] ||
                        parent.Counter != rom[0xd220] || weapon.State != rom[0xd604] || weapon.Sector != rom[0xd630] ||
                        weapon.Position != new Vector2(rom[0xd60d], rom[0xd60b]) || weapon.ZHigh != (sbyte)rom[0xd60f] ||
                        weapon.Radius != new Vector2I(rom[0xd627], rom[0xd626]) || weapon.Damage != -(sbyte)rom[0xd628],
                        context + " parent animation or reserved weapon arc differs.");
                }
                FailIf(controller.Active || controller.Weapon is not null || rom.Sounds.Count(id => id == SoundId.SndBigSword) != 1 ||
                    sounds.Requests.Skip(soundStart).Count(id => id == SoundId.SndBigSword) != 1,
                    $"Seasons ITEM$0c {button} must swing and retire its reserved weapon.");
            }

            // away from a stump the Rod retains $31 and ITEM$0c can replace it.
            session.Inventory.GiveTreasure(TreasureId.RodOfSeasons, 7);
            session.Inventory.EquipA(TreasureId.RodOfSeasons);
            session.Inventory.EquipB(TreasureId.BiggoronSword);
            var competing = new BraceletRom(session.Room, session.Link.PrecisePosition, 0,
                session.Inventory.ActiveRing, game: OracleGame.Seasons);
            competing.LoadSave(session.Save);
            competing.SetNativeByte(0xccb6, session.Memory.ReadField("wActiveTileType"));
            for (int tick = 0; tick < 5; tick++)
            {
                string[] buttons = tick switch { 0 => ["attack"], 2 => ["item"], _ => [] };
                app.Step(1, Vector2.Zero, held: buttons, pressed: buttons);
                competing.Update(held: tick == 0, pressed: tick == 0, otherPressed: tick == 2,
                    item: TreasureId.RodOfSeasons, otherEquipped: TreasureId.BiggoronSword);
                bool rod = competing[0xd201] == TreasureId.RodOfSeasons;
                bool sword = competing[0xd201] == TreasureId.BiggoronSword;
                FailIf(rod != (tick < 2) || sword != (tick >= 2) ||
                    session.Entities.RodOfSeasons?.Active != rod || session.Entities.Biggoron!.Active != sword,
                    $"Seasons ITEM$07/$0c update {tick}: ROM enabled/id=${competing[0xd200]:x2}/${competing[0xd201]:x2}, game Rod={session.Entities.RodOfSeasons?.Active}, Biggoron={session.Entities.Biggoron!.Active}.");
            }
        }
        finally { root.Free(); }
    }
}
