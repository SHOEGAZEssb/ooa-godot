using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    // the hosts name their own predicates. alternatives are ORed, conditions within one are ANDed.
    private readonly record struct VisibilityCheck(string Kind, int Value, bool Set = true, int Room = -1, int Group = -1);
    private sealed class NpcVisibility(NativeRomAssets source)
    {
        private readonly StringBuilder _rows = new("# id\tsubid\tvar03\talternative\tkind\tgroup\troom\tvalue\texpected-set\tsource\n");
        private int Symbol(string name) => source._symbols[name];
        private int Flag(string name)
        {
            int value = source._symbols.Flags.IndexOf("GLOBALFLAG_" + name);
            return value >= 0 ? value : throw new InvalidDataException($"Missing visibility flag {name}.");
        }
        private VisibilityCheck Global(string name, bool set = true) => new("global", Flag(name), set);
        private static VisibilityCheck Room(int mask, bool set = true) => new("current-room", mask, set);
        private static VisibilityCheck At(int group, int room, int mask, bool set = true) => new("specific-room", mask, set, room, group);
        private static VisibilityCheck Treasure(int id, bool set = true) => new("treasure", id, set);
        private static VisibilityCheck Essence(int mask, bool set = true) => new("essence", mask, set);
        private VisibilityCheck Memory(string name, int mask, bool set, string kind = "wram") =>
            new(kind, mask, set, 0xc000 | (Symbol(name) & 0x3fff));
        private VisibilityCheck Linked(bool set = true) => source._ages ? new("linked", 0, set)
            : Memory("wIsLinkedGame", 1, set, "runtime-equals");

        private void Variant(int id, int sub, int variant, int alternative, string origin, params VisibilityCheck[] checks)
        {
            string key = variant < 0 ? "*" : variant.ToString("x2");
            foreach (var check in checks)
            {
                string group = check.Group < 0 ? "-" : check.Group.ToString();
                string room = check.Room < 0 ? "-" : check.Room.ToString("x2");
                // the Zelda source adapter emits the two operands using Convert.ToHexString.
                string value = check.Value.ToString(origin == "zelda.s:zelda_state0@subid9" ? "X2" : "x2");
                _rows.Append($"{id:x2}\t{sub:x2}\t{key}\t{alternative}\t{check.Kind}\t{group}\t{room}\t{value}\t{(check.Set ? 1 : 0)}\t{origin}\n");
            }
        }
        private void Rule(int id, int sub, string origin, params VisibilityCheck[] checks) => Variant(id, sub, -1, 0, origin, checks);
        private void Or(int id, int sub, int alternative, string origin, params VisibilityCheck[] checks) =>
            Variant(id, sub, -1, alternative, origin, checks);

        public string Read()
        {
            if (source._ages) Ages();
            else Seasons();
            return _rows.ToString();
        }

        private void Ages()
        {
            var finished = Global("FINISHEDGAME");
            var playing = Global("FINISHEDGAME", false);
            var intro = Global("INTRO_DONE", false);
            var rescued = Global("SAVED_NAYRU");
            var postZelda = Global("GOT_RING_FROM_ZELDA");
            var seed = Treasure(0x36);
            var beforeTower = Global("PRE_BLACK_TOWER_CUTSCENE_DONE", false);
            var beforeBombs = Global("0b", false);
            var free = Room(0x40,false);
            var later = Room(0x80,false);
            var inPalace = At(4,0xfc,0x80);
            Rule(0x4d,3,"ambi.s:@initSubid03",free);
            Rule(0x4d,6,"ambi.s:@initSubid06",later);
            Rule(0x4d,10,"ambi.s:@initSubid0a",Linked(),inPalace);
            Variant(0x5d,2,0,0,"bear.s:@initSubid02",Global("INTRO_DONE"),playing,Global("MAKU_TREE_SAVED"));
            Variant(0x5d,2,1,0,"bear.s:@var03IsNonzero",finished);
            Rule(0x39,2,"monkeyMain.s:@subid2Init",intro);
            Rule(0x39,3,"monkeyMain.s:@subid3Init",intro);
            Variant(0x39,7,0,0,"monkeyMain.s:@subid7Init_0",playing,rescued);
            Variant(0x39,7,1,0,"monkeyMain.s:@subid7Init_1",finished);
            Variant(0x39,7,2,0,"monkeyMain.s:@subid7Init_2",playing,Global("MAKU_TREE_SAVED"));
            Rule(0x83,0,"bombUpgradeFairy.s:@state0",Global("GOT_BOMB_UPGRADE_FROM_FAIRY",false),Room(1));
            Rule(0x3c,2,"boy.s:@initSubid02",Treasure(0x19));
            Or(0x3c,2,1,"boy.s:@initSubid02",new VisibilityCheck("game-progress-1",0,false));
            Rule(0x3c,3,"boy.s:@initSubid03",free);
            Rule(0x3c,4,"boy.s:@initSubid04",free);
            Rule(0x3c,16,"boy.s:@initSubid10",finished);
            Rule(0x3f,0,"boy2.s:@@state0",playing,beforeBombs);
            Progress(1,0x3f,1,"boy2.s:@subid1",3);
            Rule(0x3f,2,"boy2.s:@@state0",free);
            Rule(0xca,1,"scriptHelper.s:troySubid1Script",playing);

            for (int sub = 5; sub <= 10; sub++)
            {
                Rule(0x49,sub,"forestFairy.s:forestFairy_subid05-0a", Global("WON_FAIRY_HIDING_GAME"),
                    Global("FOREST_UNSCRAMBLED"),At(0,0x90,0x40,sub >= 8));
                if (sub >= 8) Rule(0x49,sub,"forestFairy.s:forestFairy_subid08-0a",playing);
            }
            foreach (int sub in new[] {12,13}) Rule(0x49,sub,"forestFairy.s:forestFairy_subid0c-0d",finished);
            Rule(0x49,11,"forestFairy.s:forestFairy_subid0b",finished);
            foreach (int sub in new[] {16,14,15})
                Rule(0x49,sub,sub == 16 ? "forestFairy.s:forestFairy_subid10" : "forestFairy.s:forestFairy_subid0e",
                    Global("GOT_FLUTE",false), Global("FOREST_UNSCRAMBLED",false), Global("COMPANION_LOST_IN_FOREST"));
            Rule(0x8b,2,"goronElder.s:@subid2",finished);
            Rule(0x72,0,"kingMoblinDefeated.s:@subid0State0",Global("MOBLINS_KEEP_DESTROYED"),free);
            Rule(0x9c,0,"kingZora.s:@subid0State0",Global("KING_ZORA_CURED"));
            Rule(0x31,7,"impaInCutscene.s:@init7",Essence(4),Linked(),Global("GOT_RING_FROM_ZELDA",false));
            for (int sub = 4; sub <= 5; sub++)
            {
                Rule(0x31,sub,$"impaInCutscene.s:@init{sub}",Linked(sub == 5));
                Rule(0x31,sub,"impaInCutscene.s:@preBlackTowerCutscene",seed,beforeTower);
            }
            Rule(0x4c,4,"bird.s:@initSubid04",Essence(4),Linked(),Global("GOT_RING_FROM_ZELDA",false));
            Rule(0x68,0,"rosa.s:@@state0",Linked(),Essence(4,false));
            Rule(0x68,1,"scripts.s:rosa_subid01Script",Linked());
            for (int i = 0; i <= 1; i++)
                Variant(0x58,1,i,0,"bank0.s:getBlackTowerProgress",At(0,0x90,0x40,false),At(0,0xba,0x40,i==1));
            Rule(0x58,2,"hardhatWorker.s:@@state0",Essence(8,false));
            const string subrosian = "subrosian.s:subrosian_subid00";
            Rule(0x4e,0,subrosian,Linked());
            Rule(0x4e,2,"scripts.s:subrosianAtGoronDanceScript_greenNpc",Linked());
            Progress(2,0x4e,0,subrosian,5);
            Or(0x4e,0,1,subrosian,Linked(),new("game-progress-2",7));

            var bridge = Global("SYMMETRY_BRIDGE_BUILT",false);
            foreach (int baseId in new[] {0,0xb0,0xc0,0xd0})
            for (int i = baseId == 0 ? 0 : 2; i <= 4; i++)
            {
                Rule(0x9a,baseId+i,"carpenter.s:@state0",bridge,Linked(false));
                Or(0x9a,baseId+i,1,"carpenter.s:@state0",bridge,Linked(),postZelda);
            }
            Rule(0x54,0,"mamamuDog.s:@state0",playing);
            Or(0x54,0,1,"mamamuDog.s:@state0",Global("RETURNED_DOG"));
            Or(0x54,0,2,"mamamuDog.s:@state0",Room(0x20,false));
            for (int i = 0; i < 4; i++)
                Variant(0x54,1,i,0,"mamamuDog.s:dog_subid01",Global("RETURNED_DOG",false),At(0,0xe7,0x80),
                    Memory("wMamamuDogLocation",i,true,"runtime-equals"));
            Rule(0x41,0,"miscMan.s:@subid0",playing,beforeBombs);
            for (int i = 1; i <= 6; i++) Progress(1,0x41,i,"miscMan.s:@subidNonzero",i-1);
            Rule(0x44,0,"miscMan2.s:@subid0",playing);
            Rule(0x42,0,"mustacheMan.s:@subid0",playing);
            Rule(0x52,2,"oldMan.s:@@state0",playing);
            Rule(0x45,0,"pastOldLady.s:@subid0",playing);
            Progress(2,0x45,1,"pastOldLady.s:@subid1",0,1,2,3);
            Progress(1,0x3d,2,"oldLady.s:@initSubid2",2);
            Progress(2,0x3a,8,"villager.s:@initSubid08",4,5,6,7);
            Progress(2,0x3b,3,"femaleVillager.s:@initSubid03",0,2,3,4,5,6,7);
            Progress(2,0x3b,4,"femaleVillager.s:@initSubid04",1);
            const string helper = "scriptHelper.s:linkedNpc_checkShouldSpawn";
            Rule(0x3d,4,helper,Linked());
            Rule(0x3d,4,"scriptHelper.s:@checkd4",Essence(8));
            Rule(0x3d,5,helper,Linked());
            Rule(0x3d,5,"scriptHelper.s:@checkd2_2",Essence(2));
            Rule(0xcb,0,helper,Linked());
            Rule(0x66,15,"goron.s:goronSubid0f;"+helper,Linked());
            Rule(0x4e,3,"subrosian.s:subrosian_subid03;"+helper,Linked());
            Rule(0x3b,6,helper,Linked());
            Rule(0xcd,0,helper,Linked());
            Rule(0x4e,4,helper,Linked());
            Rule(0xd6,0,helper,Linked());
            Rule(0xcb,0,"scriptHelper.s:@checkd1",Essence(1));
            Rule(0xd5,0,helper,Linked());
            Rule(0xd5,0,"scriptHelper.s:@checkd2",Essence(2));
            Progress(1,0x3b,1,"femaleVillager.s:@initSubid01",0,1,2);
            Progress(1,0x3b,2,"femaleVillager.s:@initSubid02",3,4,5);
            Progress(1,0x3a,4,"villager.s:@initSubid04",0,1,5);
            Progress(1,0x3a,5,"villager.s:@initSubid05",4);
            Progress(1,0x44,2,"miscMan2.s:@subid2",0,1,2);
            Progress(1,0x44,3,"miscMan2.s:@subid3",3,4,5);
            Rule(0x44,4,"miscMan2.s:@subid4",new VisibilityCheck("game-progress-2",3,false));
            Progress(2,0x3b,5,"femaleVillager.s:@initSubid05",0,1,2,3,5,6);
            Progress(2,0x3a,6,"villager.s:@initSubid06",0,1,2);
            Progress(2,0x3a,7,"villager.s:@initSubid07",3,4,5,6,7);
            Progress(2,0x38,0,"pastGirl.s:@subid0Init",0,3,4,5,6,7);
            Progress(2,0x43,1,"pastGuy.s:@subid1",1,2);
            Progress(2,0x43,2,"pastGuy.s:@subid2",3,4,7);

            const string impa = "impaNpc.s:getImpaNpcState";
            var flame = Global("FLAME_OF_DESPAIR_LIT");
            var tower = Global("PRE_BLACK_TOWER_CUTSCENE_DONE");
            foreach (int variant in new[] {0,1,2,3,4,5,9,10,11,13,14})
            {
                bool linked = variant >= 9;
                int state = linked ? variant - 9 : variant;
                Variant(0x4f,0,variant,0,impa,playing,At(0,0x83,0x80,state != 0));
                Variant(0x4f,0,variant,0,"impaNpc.s:impaNpc_subid00",Linked(linked));
                if (state < 1) continue;
                Variant(0x4f,0,variant,0,impa,Treasure(0x11,state >= 2));
                if (state < 2) continue;
                Variant(0x4f,0,variant,0,impa,Global("SAVED_NAYRU",state == 5));
                if (state == 5) Variant(0x4f,0,variant,0,impa,Treasure(0x36,false));
                else
                {
                    Variant(0x4f,0,variant,0,impa,Global("GOT_RING_FROM_ZELDA",state == 4));
                    if (state is 2 or 3) Variant(0x4f,0,variant,0,impa,Essence(4,state == 3));
                }
            }
            for (int sub = 1; sub <= 2; sub++)
                Rule(0x4f,sub,impa,playing,At(0,0x83,0x80),Treasure(0x11),rescued,seed,tower,flame with { Set = sub == 2 });
            Rule(0x36,10,"nayru.s:@init0a",Linked(),seed,beforeTower);
            Rule(0x36,11,"nayru.s:@init0b",playing,rescued,Treasure(0x36,false));
            Rule(0x36,12,"nayru.s:@init0c",playing,tower,flame with { Set = false });
            Rule(0x36,13,"nayru.s:@init0d",flame,playing);
            Rule(0x36,0x13,"nayru.s:@init13",finished);
            Rule(0xad,4,"zelda.s:@initSubid04",Linked(),seed,beforeTower);
            Rule(0xad,7,"zelda.s:@initSubid07",postZelda,Treasure(0x36,false));
            Rule(0xad,8,"zelda.s:@initSubid08",Linked(),tower,flame with { Set = false });
            for (int i = 0; i <= 1; i++)
                Variant(0x43,0,i,0,"pastGuy.s:@subid0",playing,Global("0b",i==1));
            Variant(0x59,0,0,0,"poe.s:@initSubid00",free,At(0,0x2e,0x40,false));
            Variant(0x59,0,1,0,"poe.s:@initSubid01",At(0,0x7c,0x40),free);
            Variant(0x59,0,2,0,"poe.s:@initSubid02",Room(0x20,false),Room(0x40),At(0,0x2e,0x40));
            Rule(0x55,0,"scriptHelper.s:postmanScript",Room(0x20,false));
            Rule(0x6d,0,"possessedNayru.s:@state0",Global("BEAT_POSSESSED_NAYRU",false));
            for (int sub = 0; sub <= 1; sub++)
            {
                Rule(0x69,sub,"rafton.s:@state0",later);
                Rule(0x69,sub,$"rafton.s:@initSubid{sub:x2}",Global("RAFTON_CHANGED_ROOMS",sub==1));
            }
            Rule(0x37,3,"ralph.s:@initSubid03",Global("GAVE_ROPE_TO_RAFTON"),free);
            Rule(0x37,9,"ralph.s:@initSubid09",Global("RALPH_ENTERED_AMBIS_PALACE",false),Essence(0x20));
            Rule(0x37,10,"ralph.s:@initSubid0a",seed,beforeTower,Global("RALPH_ENTERED_BLACK_TOWER",false));
            Rule(0x37,0x11,"ralph.s:@initSubid11",finished);
            Rule(0x37,0x12,"ralph.s:@initSubid12",Linked(),inPalace);
            Rule(0x4b,6,"rabbitMain.s:@initSubid6",Essence(0x40),inPalace with { Set=false });
            for (int sub = 0; sub <= 1; sub++)
            for (int variant = 0; variant <= 1; variant++)
                Variant(0x40,sub,variant,0,$"soldier.s:soldierSubid{variant:x2}",playing,Global("0b",variant==1));
            Rule(0x40,11,"soldier.s:soldierSubid0b",beforeBombs,Treasure(0x24));
            Rule(0x48,7,"tokay.s:@initSubid07",Linked(false));
            Rule(0x48,11,"tokay.s:@initSubid0b",Linked(),Treasure(0x15,false),later);
            Rule(0x48,16,"tokay.s:@initSubid10",Essence(4),Memory("wDimitriState",2,false));
            Rule(0xab,16,"zora.s:@subid10",Room(0x20,false),Essence(0x40));
            for (int sub = 0x11; sub <= 0x12; sub++)
            {
                Rule(0xab,sub,$"zora.s:@subid{sub:x2}",Linked(sub == 0x12));
                Rule(0xab,sub,"zora.s:@deleteIfFlagSet",free);
            }
            Rule(0xbf,12,"symmetryNpc.s:@subid0cInit",Global("TUNI_NUT_PLACED"));
            for (int sub = 6; sub <= 9; sub++) Rule(0xab,sub,"zora.s:@state0",Global("KING_ZORA_CURED"));
        }

        private void Progress(int table, int id, int sub, string origin, params int[] states)
        {
            for (int alt = 0; alt < states.Length; alt++)
                Or(id,sub,alt,origin,new VisibilityCheck("game-progress-"+table,states[alt]));
        }

        private void Seasons()
        {
            var rom = source._rom;
            int baseTable = Symbol("conditionalHoronNPCLookupTable");
            (int Id, int First, int Count)[] families =
            [
                (0x2d,128,7), (0x37,128,6), (0x3c,128,1), (0x3d,128,1), (0x3e,0,5), (0x3e,16,4), (0x3e,32,1), (0x80,0,4)
            ];
            for (int family = 0; family < families.Length; family++)
            {
                var (id, first, count) = families[family];
                int table = source.Pointer(baseTable, family);
                for (int i = 0; i < count; i++)
                {
                    int cursor = source.Pointer(table, i);
                    for (int alt = 0; rom[cursor] != 0; alt++, cursor++)
                    {
                        if (alt >= 11 || rom[cursor] > 11) throw new InvalidDataException($"Malformed Horon stage at {cursor:x}.");
                        var stage = new VisibilityCheck("seasons-horon", rom[cursor] - 1);
                        Or(id, first+i, alt, "miscNpcs.s:conditionalHoronNPCLookupTable", family == 6
                            ? [stage, Memory("wRoomStateModifier", 3, false, "runtime-equals")] : [stage]);
                    }
                }
            }

            var essences = Treasure(0x40);
            foreach (int id in new[] {0x2e,0x36,0x39,0x3e,0x8a,0x8b,0x8d})
            for (int state = 0; state < (id == 0x8d ? 4 : 5); state++)
            {
                int sub = state + (id == 0x36 ? 0x80 : id == 0x3e ? 0x30 : 0);
                var stage = new VisibilityCheck("seasons-sunken", state);
                if (state == 1 && id is 0x8b or 0x3e)
                {
                    for (int destroyed = 0; destroyed <= 1; destroyed++)
                    {
                        int target = id == 0x8b ? destroyed == 0 ? 0xb6 : 0x5d : destroyed == 0 ? 0x5e : 0x6e;
                        Or(id, sub, destroyed, "sunkenCityNpcs.s/miscBoyNpcs.s", stage,
                            Global("MOBLINS_KEEP_DESTROYED", destroyed != 0), new("room-id",target));
                    }
                }
                else Rule(id, sub, "sunkenCityNpcs.s/miscNpcs.s", id == 0x8d ? [stage, essences, Essence(0xfc)] : [stage]);
            }

            var finished = Global("FINISHEDGAME");
            var playing = Global("FINISHEDGAME", false);
            var pirates = Global("PIRATES_LEFT_FOR_SHIP", false);
            Rule(0xcd, 0, "linkedMasterDiver.s:@subid0", finished);
            for (int sub = 0; sub <= 1; sub++)
            {
                Rule(0x42, sub, "pirateHouseSubrosian.s", Global("PIRATES_LEFT_FOR_SHIP", sub == 1));
                Rule(0x25, sub, "mittensAndOwner.s", Room(0x40, sub == 1));
                Rule(0x26, sub, "mittensAndOwner.s", Room(0x40, sub == 1));
            }
            Rule(0x40, 9, "piratian.s", pirates);
            Rule(0x30, 0x25, "subrosian.s:interactionCode30@state0", Linked(), Global("UNBLOCKED_AUTUMN_TEMPLE"));
            Rule(0x3b, 7, "goron.s:interactionCode3b", new VisibilityCheck("seasons-goron-secret", 1));
            Rule(0x45, 0, "talon.s:@state0", Room(0x40, false));
            int zelda = Symbol("zelda_state0@subid9");
            Rule(0x44, 9, "zelda.s:zelda_state0@subid9", new("global", rom[zelda+1]), new("global", rom[zelda+9], false));
            Rule(0xa5, 8, "din.s", finished);
            Rule(0x4e, 10, "dinDancingEvent.s", finished);
            Rule(0x27, 2, "sokra.s", playing, Memory("wObtainedSeasons", 2, false));
            Rule(0x27, 0, "sokra.s", playing, Memory("wObtainedSeasons", 2, true));
            Or(0x27, 0, 1, "sokra.s", playing, At(0,0x71,0x40,false));
            Rule(0x27, 1, "sokra.s", playing);
            var asked = Global("IMPA_ASKED_TO_SAVE_ZELDA");
            var pending = Global("ZELDA_SAVED_FROM_VIRE", false);
            Rule(0x2a, 11, "bird.s", asked, pending);
            Rule(0x9d, 5, "impa.s", playing, asked, pending);

            const string mayor = "miscNpcs.s:checkMayorsHouseNPCshouldBeSeen";
            var villagers = Global("ZELDA_VILLAGERS_SEEN", false);
            var kidnapped = Global("ZELDA_KIDNAPPED_SEEN");
            Rule(0x24,0,mayor, Linked(false), playing);
            Or(0x24,0,1,mayor, Linked(), villagers);
            Or(0x24,0,2,mayor, Linked(), kidnapped);
            Rule(0x24,3,mayor, Linked(false), finished);
            int alternative = 0;
            foreach (var talk in new[] { asked with { Set = false }, pending with { Set = true } })
            {
                Or(0x9d,1,alternative++,"impa.s",playing,talk,Linked(false));
                Or(0x9d,1,alternative++,"impa.s",playing,talk,Linked(),Global("GOT_MAKU_SEED",false),villagers);
                Or(0x9d,1,alternative++,"impa.s",playing,talk,Linked(),Global("GOT_MAKU_SEED"),kidnapped);
            }
            const string ambi = "ambi.s:func_740a";
            Or(0xb8,0,alternative++,ambi,Linked(),pirates,Treasure(0x40,false));
            Or(0xb8,0,alternative++,ambi,Linked(),pirates,Essence(0xfc,false));
            Or(0xb8,1,alternative++,ambi,Linked(),pirates,essences,Essence(0xfc),Essence(0xf0,false));
            Or(0xb8,2,alternative,ambi,Linked(),pirates,essences,Essence(0xf0));
            Rule(0xb8,4,ambi, Linked(),Global("PIRATES_LEFT_FOR_SHIP"));
            Rule(0xd8,0,"linkedFountainLady.s:interactionCoded8@state0",Linked(),Global("GNARLED_KEY_GIVEN"));
            const string givers = "linkedSecredGivers.s:interactionCodedb@func_662f";
            Rule(0xdb, 0, givers, Linked(), Global("S_2d"));
            Rule(0xdb, 1, givers, Linked(), At(0, 0x81, 0x80));
            Rule(0xdb, 2, givers, Linked(), essences, Essence(0xfe));
            const string pupil = "bc_bd_be.s:func_78ce";
            Rule(0xbc,4,pupil,Linked(),essences,Essence(0xf8));
            Or(0xbc,4,1,pupil,Linked(),essences,Essence(1),Essence(2),Essence(4));
            Rule(0xca,0,"troy.s:interactionCodeca@state0",finished);
        }
    }
}
