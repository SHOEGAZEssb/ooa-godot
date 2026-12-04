using Oracle.Core;
using Oracle.Import;

if (args.Length is not (2 or 4))
{
    Console.Error.WriteLine("Usage: Oracle.Import <oracles-disasm-checkout> <generated-output-directory> [<ages.gbc> <seasons.gbc>]");
    return 2;
}

var source = Path.GetFullPath(args[0]);
var destination = Path.GetFullPath(args[1]);
try
{
    // validate both games before replacing either generated artifact
    var packs = new[] { SourceLayouts.Import(source, Game.Ages), SourceLayouts.Import(source, Game.Seasons) };
    var games = args.Length == 4 ? new[] { Game.Ages, Game.Seasons } : [];
    var native = games.Select((game, index) =>
    {
        var rom = PinnedRom.Read(args[index + 2], game);
        var warps = CompiledWarps.Import(rom, game);
        var tilesets = CompiledRoomTilesets.Import(rom, game);
        var dungeonLayouts = CompiledDungeonLayouts.Import(rom, game);
        var entrances = CompiledEntranceData.Import(rom, game, warps, tilesets, dungeonLayouts);
        return (game, Entrance: entrances, DungeonTitles: CompiledDungeonEntryTitles.Import(rom, game), LoadRules: CompiledRoomLoadRules.Import(rom, game, entrances), Warps: warps, MapEdges: CompiledMapTransitions.Import(rom, game), Tilesets: tilesets, DungeonLayouts: dungeonLayouts, WarpSurfaces: CompiledWarpSurfaces.Import(rom, game), Scripts: CompiledDungeonScripts.Import(rom, game), SwitchScripts: CompiledBreakableSwitchScripts.Import(rom, game), Objects: CompiledRoomObjects.Import(rom, game),
            Breakable: CompiledBreakableTiles.Import(rom, game), DropRules: CompiledItemDropRules.Import(rom, game), Surfaces: CompiledEnemySpawnSurfaces.Import(rom, game), Shutters: CompiledDungeonShutterRules.Import(rom, game), Rupees: game == Game.Ages ? new CompiledTreasureData(rom, game).ReadAgesRupees() : null, Walking: CompiledWalkingData.Import(rom, game), Actors: CompiledWalkingData.ImportActorMotion(rom, game), Spinners: CompiledDungeonSpinners.Import(rom, game), Ember: CompiledEmberSeeds.Import(rom, game), RangedEmber: CompiledRangedEmber.Import(rom, game), Shovel: CompiledShovelRules.Import(rom, game), Bomb: CompiledOracleBomb.Import(rom, game), BreakEdges: CompiledDungeonBreakEdges.Import(rom, game), Flippers: CompiledWalkingData.ImportFlipperMotion(rom, game), Feather: CompiledFeatherMotion.Import(rom, game), Pegasus: CompiledPegasusMotion.Import(rom, game), Boomerang: CompiledBoomerang.Import(rom, game), CrystalSwitches: CompiledCrystalSwitch.Import(rom, game), StaticObjects: CompiledDungeonStaticObjects.Import(rom, game), Minecart: CompiledMinecart.Import(rom, game), RailDoor: CompiledRailDoor.Import(rom, game), EquipmentMenu: CompiledEquipmentMenu.Import(rom, game), ShopStock: CompiledShopStock.Import(rom, game), SeedTrees: CompiledSeedTrees.Import(rom, game), SignText: CompiledSignText.Import(rom, game), DungeonMap: CompiledDungeonMap.Import(rom, game), GaleTravel: CompiledGaleTravel.Import(rom, game), Ice: CompiledIceMotion.Import(rom, game), GashaGrowth: CompiledGashaGrowth.Import(rom, game), GashaHarvest: CompiledGashaGrowth.ImportHarvest(rom, game), Depth: CompiledDepthRules.Import(rom, game), ObjectWater: CompiledObjectWaterHazards.Import(rom, game));
    }).ToArray();
    Directory.CreateDirectory(destination);
    foreach (var pack in packs)
    {
        var path = Path.Combine(destination, pack.Game.ToString().ToLowerInvariant() + ".orly");
        WriteAtomically(path, pack.Write);
        Console.WriteLine($"{pack.Game}: {pack.Count} physical layouts -> {path}");
    }

    foreach (var (game, entrance, dungeonTitles, loadRules, warps, mapEdges, tilesets, dungeonLayouts, warpSurfaces, scripts, switchScripts, objects, breakable, dropRules, surfaces, shutters, rupees, walking, actors, spinners, ember, rangedEmber, shovel, bomb, breakEdges, flippers, feather, pegasus, boomerang, crystalSwitches, staticObjects, minecart, railDoor, equipmentMenu, shopStock, seedTrees, signText, dungeonMap, galeTravel, ice, gashaGrowth, gashaHarvest, depth, objectWater) in native)
    {
        var path = Path.Combine(destination, game.ToString().ToLowerInvariant());
        WriteAtomically(path + ".orad", entrance.Write);
        WriteAtomically(path + ".orlr", stream => loadRules.Write(stream, game));
        if (dungeonTitles is not null)
            WriteAtomically(path + ".ordn", stream => dungeonTitles.Write(stream, game));
        WriteAtomically(path + ".orob", objects.Write);
        WriteAtomically(path + ".orwp", warps.Write);
        WriteAtomically(path + ".orws", warpSurfaces.Write);
        WriteAtomically(path + ".orst", mapEdges.Write);
        WriteAtomically(path + ".orat", tilesets.Write);
        WriteAtomically(path + ".ordl", dungeonLayouts.Write);
        WriteAtomically(path + ".orsc", scripts.Write);
        if (switchScripts is not null)
            WriteAtomically(path + ".orcx", switchScripts.Write);
        WriteAtomically(path + ".orsp", surfaces.Write);
        WriteAtomically(path + ".orbk", breakable.Write);
        WriteAtomically(path + ".orir", dropRules.Write);
        WriteAtomically(path + ".ores", shutters.Write);
        if (rupees is not null)
            WriteAtomically(path + ".orur", rupees.Write);
        WriteAtomically(path + ".orwk", stream => stream.Write(walking));
        WriteAtomically(path + ".orfl", stream => stream.Write(actors));
        WriteAtomically(path + ".orsu", stream => stream.Write(spinners));
        WriteAtomically(path + ".oret", stream => stream.Write(ember));
        WriteAtomically(path + ".orer", stream => stream.Write(rangedEmber));
        WriteAtomically(path + ".orsj", stream => stream.Write(shovel));
        WriteAtomically(path + ".orbu", stream => stream.Write(bomb));
        WriteAtomically(path + ".orbe", stream => stream.Write(breakEdges));
        WriteAtomically(path + ".orfi", stream => stream.Write(flippers));
        WriteAtomically(path + ".orjm", stream => stream.Write(feather));
        WriteAtomically(path + ".orpg", stream => stream.Write(pegasus));
        WriteAtomically(path + ".orbm", stream => stream.Write(boomerang));
        WriteAtomically(path + ".orcs", stream => stream.Write(crystalSwitches));
        WriteAtomically(path + ".orsd", stream => stream.Write(staticObjects));
        WriteAtomically(path + ".ormc", stream => stream.Write(minecart));
        WriteAtomically(path + ".orrd", stream => stream.Write(railDoor));
        WriteAtomically(path + ".orem", stream => stream.Write(equipmentMenu));
        WriteAtomically(path + ".orhs", stream => stream.Write(shopStock));
        WriteAtomically(path + ".orut", stream => stream.Write(seedTrees));
        WriteAtomically(path + ".orsg", stream => stream.Write(signText));
        WriteAtomically(path + ".ordm", stream => stream.Write(dungeonMap));
        WriteAtomically(path + ".orgt", stream => stream.Write(galeTravel));
        WriteAtomically(path + ".oric", stream => stream.Write(ice));
        WriteAtomically(path + ".orgg", stream => stream.Write(gashaGrowth));
        WriteAtomically(path + ".orgh", stream => stream.Write(gashaHarvest));
        WriteAtomically(path + ".orhz", objectWater.Write);
        if (depth is not null)
            WriteAtomically(path + ".orde", stream => stream.Write(depth));
        Console.WriteLine($"{game}: room objects, room admission and walking tables -> {path}.*");
    }

    return 0;
}
catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

static void WriteAtomically(string path, Action<Stream> write)
{
    var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
    try
    {
        using (var stream = File.Create(temporary))
            write(stream);
        File.Move(temporary, path, overwrite: true);
    }
    finally
    {
        File.Delete(temporary);
    }
}
