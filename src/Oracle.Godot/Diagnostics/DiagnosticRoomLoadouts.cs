using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Applies opt-in equipment to a room after shared mechanics have been composed.</summary>
internal static class DiagnosticRoomLoadouts
{
    internal static void Apply(RoomOpeningOptions options, LogicalRoomWalkPreview play, Game game,
        Func<string, string, MemoryStream?> open, int facing)
    {
        var name = game.ToString().ToLowerInvariant();
        if (options.FixtureBracelet)
        {
            Require("orbk");
            if (!Has($"{name}-dungeon-pot", "orlu") && !(game == Game.Ages && Has("ages-bracelet-stone", "orbl")))
                throw Missing("bracelet artwork");
            play.EquipFixtureBracelet();
        }
        if (options.FixtureShovel)
        {
            Require("orbk");
            Require("orsj");
            Require("orsk", "-shovel-north");
            play.EquipFixtureShovel();
        }
        if (options.FixtureBomb)
        {
            Require("orbk");
            Require("orbu");
            Require("orbv", "-oracle-bomb");
            play.EquipFixtureBombs();
        }
        if (options.FixtureFlippers)
        {
            Require("orfi");
            Require("orfw", "-flippers-east");
            play.EquipFixtureFlippers(options.FixtureZoraRing ? (byte)0x3c : options.FixtureSwimmersRing ? (byte)0x15 : null,
                options.FixtureMermaid);
        }
        if (options.FixtureFeather || options.FixtureRunningJump)
        {
            Require("orjm");
            Require("orjf", "-roc-feather-east");
            play.EquipFixtureFeather();
        }
        if (options.FixturePegasus || options.FixtureRunningJump)
        {
            Require("orpg");
            Require("orpx", "-pegasus-start");
            play.EquipFixturePegasus();
        }
        if (options.FixtureOverworldMap)
            play.SeedOverworldMapFixture();
        if (options.FixtureGale is not null)
            play.EquipFixtureGaleSeeds(options.FixtureGale.Split(',').Select(room => Convert.ToByte(room, 16)));
        if (options.FixtureDungeonMap)
            play.SeedDungeonMapFixture();
        if (options.FixtureEquipment)
        {
            Require("orem");
            Require("orev", "-equipment");
            play.SeedEquipmentFixture();
        }
        if (options.RingEquipmentFixture)
        {
            Require("orer", "-ring-equipment");
            Require("orea", "-ring-equipment");
            play.SeedRingEquipment();
        }
        if (options.FixtureBoomerang)
        {
            Require("orer");
            Require("orbm");
            Require("orbs", "-boomerang");
            play.EquipFixtureBoomerang();
        }
        if (options.FixtureMystery)
            play.EquipFixtureMysterySeeds();
        if (options.ShieldFixture)
        {
            Require("orwd", "-wooden-shield");
            play.EquipFixtureWoodenShield();
        }
        if (options.Actors && (options.FixtureEmber || options.FixtureRangedEmber))
        {
            Require("oret");
            Require("orse", "-ember-satchel");
            if (options.FixtureRangedEmber)
            {
                Require("orer");
                play.EquipFixtureRangedSeeds(options.RangedEmberCount);
            }
            else
                play.EquipFixtureEmberSeeds();
        }
        if (options.Actors && options.FixtureHeartPieces is int count)
        {
            Require("orhp", "-heart-piece-ground");
            Require("orhc", "-heart-piece");
            play.SeedHeartPieceFixture(count);
        }
        if (options.FixtureKey)
            play.GrantFixtureKey();
        if (options.FixtureBossKey)
            play.GrantFixtureKey(bossKey: true);
        if (options.FixtureSword)
        {
            using var sword = open($"{name}-link-swing", "orsw") ?? throw Missing("sword artwork");
            using var smoke = open(game == Game.Ages ? "ages-enemy-defeat" : "seasons-temple-defeat", "ordp")
                ?? throw Missing("defeat artwork");
            play.EquipFixtureSword(LinkSwordArtwork.Read(sword, game), DeathPuffArtwork.Read(smoke, game),
                facing: facing, swordShortcutOnA: options.OrdinaryTemplePreview || options.SharedMakuRescue);
            if (options.SeedTreeFixture.HasValue)
                play.EquipFixtureSeedSatchel();
        }

        void Require(string extension, string suffix = "")
        {
            if (!Has(name + suffix, extension))
                throw Missing($"{name}{suffix}.{extension}");
        }

        bool Has(string asset, string extension)
        {
            using var pack = open(asset, extension);
            return pack is not null;
        }
    }

    private static InvalidDataException Missing(string asset) =>
        new($"Generate the native {asset} to use this fixture.");
}
