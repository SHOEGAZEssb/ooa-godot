namespace Oracles;

/// <summary>Interaction dispatch IDs from the Ages table. Interpret subIDs within that game.</summary>
public static class AgesInteractionId
{
    // constants/ages/interactions.s: INTERAC_TOGGLE_FLOOR
    public const int ToggleFloor = 0x15;
    // constants/ages/interactions.s: INTERAC_MINECART_GATE
    public const int MinecartGate = 0x1b;
    // constants/ages/interactions.s: INTERAC_DUNGEON_EVENTS
    public const int DungeonEvents = 0x21;
    // constants/ages/interactions.s: INTERAC_FLOOR_COLOR_CHANGER
    public const int FloorColorChanger = 0x22;
    // constants/ages/interactions.s: INTERAC_EXTENDABLE_BRIDGE
    public const int ExtendableBridge = 0x23;
    // constants/ages/interactions.s: INTERAC_TRIGGER_TRANSLATOR
    public const int TriggerTranslator = 0x24;
    // constants/ages/interactions.s: INTERAC_TILE_FILLER
    public const int TileFiller = 0x25;
    // constants/ages/interactions.s: INTERAC_OLD_MAN_WITH_RUPEES
    public const int OldManWithRupees = 0x2e;
    // constants/ages/interactions.s: INTERAC_PLAY_NAYRU_MUSIC
    public const int PlayNayruMusic = 0x2f;
    // constants/ages/interactions.s: INTERAC_SHOOTING_GALLERY
    public const int ShootingGallery = 0x30;
    // constants/ages/interactions.s: INTERAC_IMPA_IN_CUTSCENE
    public const int ImpaInCutscene = 0x31;
    // constants/ages/interactions.s: INTERAC_SMOG_BOSS
    public const int SmogBoss = 0x33;
    // constants/ages/interactions.s: INTERAC_NAYRU
    public const int Nayru = 0x36;
    // constants/ages/interactions.s: INTERAC_RALPH
    public const int Ralph = 0x37;
    // constants/ages/interactions.s: INTERAC_PAST_GIRL
    public const int PastGirl = 0x38;
    // constants/ages/interactions.s: INTERAC_MALE_VILLAGER
    public const int MaleVillager = 0x3a;
    // constants/ages/interactions.s: INTERAC_FEMALE_VILLAGER
    public const int FemaleVillager = 0x3b;
    // constants/ages/interactions.s: INTERAC_BOY
    public const int Boy = 0x3c;
    // constants/ages/interactions.s: INTERAC_OLD_LADY
    public const int OldLady = 0x3d;
    // constants/ages/interactions.s: INTERAC_BOY_2
    public const int Boy2 = 0x3f;
    // constants/ages/interactions.s: INTERAC_SOLDIER
    public const int Soldier = 0x40;
    // constants/ages/interactions.s: INTERAC_MISC_MAN
    public const int MiscMan = 0x41;
    // constants/ages/interactions.s: INTERAC_MUSTACHE_MAN
    public const int MustacheMan = 0x42;
    // constants/ages/interactions.s: INTERAC_PAST_GUY
    public const int PastGuy = 0x43;
    // constants/ages/interactions.s: INTERAC_MISC_MAN_2
    public const int MiscMan2 = 0x44;
    // constants/ages/interactions.s: INTERAC_AMBI
    public const int Ambi = 0x4d;
    // constants/ages/interactions.s: INTERAC_PAST_OLD_LADY
    public const int PastOldLady = 0x45;
    // constants/ages/interactions.s: INTERAC_TOKAY
    public const int Tokay = 0x48;
    // constants/ages/interactions.s: INTERAC_FOREST_FAIRY
    public const int ForestFairy = 0x49;
    // constants/ages/interactions.s: INTERAC_RABBIT
    public const int Rabbit = 0x4b;
    // constants/ages/interactions.s: INTERAC_SUBROSIAN
    public const int Subrosian = 0x4e;
    // constants/ages/interactions.s: INTERAC_IMPA_NPC
    public const int ImpaNpc = 0x4f;
    // constants/ages/interactions.s: INTERAC_DUMBBELL_MAN
    public const int DumbbellMan = 0x51;
    // constants/ages/interactions.s: INTERAC_OLD_MAN
    public const int OldMan = 0x52;
    // constants/ages/interactions.s: INTERAC_MAMAMU_YAN
    public const int MamamuYan = 0x53;
    // constants/ages/interactions.s: INTERAC_MAMAMU_DOG
    public const int MamamuDog = 0x54;
    // constants/ages/interactions.s: INTERAC_POSTMAN
    public const int Postman = 0x55;
    // constants/ages/interactions.s: INTERAC_PICKAXE_WORKER
    public const int PickaxeWorker = 0x57;
    // constants/ages/interactions.s: INTERAC_HARDHAT_WORKER
    public const int HardhatWorker = 0x58;
    // constants/ages/interactions.s: INTERAC_POE
    public const int Poe = 0x59;
    // constants/ages/interactions.s: INTERAC_OLD_ZORA
    public const int OldZora = 0x5a;
    // constants/ages/interactions.s: INTERAC_TOILET_HAND
    public const int ToiletHand = 0x5b;
    // constants/ages/interactions.s: INTERAC_MASK_SALESMAN
    public const int MaskSalesman = 0x5c;
    // constants/ages/interactions.s: INTERAC_BEAR
    public const int Bear = 0x5d;
    // constants/ages/interactions.s: INTERAC_LEVER
    public const int Lever = 0x61;
    // constants/ages/interactions.s: INTERAC_ACCESSORY
    public const int Accessory = 0x63;
    // constants/ages/interactions.s: INTERAC_COMEDIAN
    public const int Comedian = 0x65;
    // constants/ages/interactions.s: INTERAC_GORON
    public const int Goron = 0x66;
    // constants/ages/interactions.s: INTERAC_ROSA
    public const int Rosa = 0x68;
    // constants/ages/interactions.s: INTERAC_RAFTON
    public const int Rafton = 0x69;
    // constants/ages/interactions.s: INTERAC_CHEVAL
    public const int Cheval = 0x6a;
    // constants/ages/interactions.s: INTERAC_MISCELLANEOUS_1
    public const int Miscellaneous1 = 0x6b;
    // constants/ages/interactions.s: INTERAC_COMPANION_SCRIPTS
    public const int CompanionScripts = 0x71;
    // constants/ages/interactions.s: INTERAC_KING_MOBLIN_DEFEATED
    public const int KingMoblinDefeated = 0x72;
    // constants/ages/interactions.s: INTERAC_GHINI_HARASSING_MOOSH
    public const int GhiniHarassingMoosh = 0x73;
    // constants/ages/interactions.s: INTERAC_DECORATION
    public const int Decoration = 0x80;
    // constants/ages/interactions.s: INTERAC_SARCOPHAGUS
    public const int Sarcophagus = 0x82;
    // constants/ages/interactions.s: INTERAC_BOMB_UPGRADE_FAIRY
    public const int BombUpgradeFairy = 0x83;
    // constants/ages/interactions.s: INTERAC_MAKU_FLOWER
    public const int MakuFlower = 0x86;
    // constants/ages/interactions.s: INTERAC_MAKU_TREE
    public const int MakuTree = 0x87;
    // constants/ages/interactions.s: INTERAC_REMOTE_MAKU_CUTSCENE
    public const int RemoteMakuCutscene = 0x8a;
    // constants/ages/interactions.s: INTERAC_GORON_ELDER
    public const int GoronElder = 0x8b;
    // constants/ages/interactions.s: INTERAC_TOKAY_CUTSCENE_EMBER_SEED
    public const int TokayCutsceneEmberSeed = 0x8f;
    // constants/ages/interactions.s: INTERAC_MISC_PUZZLES
    public const int MiscPuzzles = 0x90;
    // constants/ages/interactions.s: INTERAC_PATCH
    public const int Patch = 0x94;
    // constants/ages/interactions.s: INTERAC_CARPENTER
    public const int Carpenter = 0x9a;
    // constants/ages/interactions.s: INTERAC_RAFTWRECK_CUTSCENE
    public const int RaftwreckCutscene = 0x9b;
    // constants/ages/interactions.s: INTERAC_TOKKEY
    public const int Tokkey = 0x9d;
    // constants/ages/interactions.s: INTERAC_WATER_PUSHBLOCK
    public const int WaterPushblock = 0x9e;
    // constants/ages/interactions.s: INTERAC_KING_ZORA
    public const int KingZora = 0x9c;
    // constants/ages/interactions.s: INTERAC_ZORA
    public const int Zora = 0xab;
    // constants/ages/interactions.s: INTERAC_BOOK_OF_SEALS_PODIUM
    public const int BookOfSealsPodium = 0xb4;
    // constants/ages/interactions.s: INTERAC_CHILD_JABU
    public const int ChildJabu = 0xba;
    // constants/ages/interactions.s: INTERAC_ZELDA
    public const int Zelda = 0xad;
    // constants/ages/interactions.s: INTERAC_PUSHBLOCK_SYNCHRONIZER
    public const int PushBlockSynchronizer = 0xbd;
    // constants/ages/interactions.s: INTERAC_SYMMETRY_NPC
    public const int SymmetryNpc = 0xbf;
    // constants/ages/interactions.s: INTERAC_PIRATE_SHIP
    public const int PirateShip = 0xc2;
    // constants/ages/interactions.s: INTERAC_PIRATE_CAPTAIN
    public const int PirateCaptain = 0xc3;
    // constants/ages/interactions.s: INTERAC_PIRATE
    public const int Pirate = 0xc4;
    // constants/ages/interactions.s: INTERAC_TINGLE
    public const int Tingle = 0xc8;
    // constants/ages/interactions.s: INTERAC_TROY
    public const int Troy = 0xca;
    // constants/ages/interactions.s: INTERAC_LINKED_GAME_GHINI
    public const int LinkedGameGhini = 0xcb;
    // constants/ages/interactions.s: INTERAC_PLEN
    public const int Plen = 0xcc;
    // constants/ages/interactions.s: INTERAC_MASTER_DIVER
    public const int MasterDiver = 0xcd;
    // constants/ages/interactions.s: INTERAC_GREAT_FAIRY
    public const int GreatFairy = 0xd5;
    // constants/ages/interactions.s: INTERAC_MISCELLANEOUS_2
    public const int Miscellaneous2 = 0xdc;
    // constants/ages/interactions.s: INTERAC_KNOW_IT_ALL_BIRD
    public const int KnowItAllBird = 0xe3;
    // constants/ages/interactions.s: INTERAC_RAFT
    public const int Raft = 0xe6;
    // constants/ages/interactions.s: INTERAC_HARP_OF_AGES_SPAWNER
    public const int HarpOfAgesSpawner = 0xb3;
    // constants/ages/interactions.s: INTERAC_PLAY_HARP_SONG
    public const int PlayHarpSong = 0xc5;
}
