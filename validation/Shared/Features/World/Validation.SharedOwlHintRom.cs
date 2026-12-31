namespace Oracles;

public sealed partial class ValidationRoot
{
    private static void CompareOwlHintRom(GameRoot root, int hint, string message)
    {
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var room = rooms.CurrentRoom;
        var game = rooms.SaveData.Game;
        var entities = session.Entities;
        var link = root._scene.Player;
        var text = root._scene.Dialogue;
        var inventory = link.Inventory;
        const int mysteryIndex = TreasureId.MysterySeeds - TreasureId.EmberSeeds;
        var app = new ApplicationValidationFixture(root);
        var owl = entities.Entities<OwlStatueRoomEntity>().Single();
        link.WarpTo(owl.Position + Vector2.Down * OracleRoomData.MetatileSize);
        app.Step(12, Vector2.Up);
        EnsureSeedSatchel(inventory);
        inventory.GiveTreasure(TreasureId.MysterySeeds, 8);
        inventory.SelectSatchelSeeds(mysteryIndex);
        inventory.EquipA(TreasureId.SeedSatchel);

        var native = new BraceletRom(room, link.PrecisePosition, ObjectDirection.Up, inventory.ActiveRing, game: game);
        native.LoadSave(rooms.SaveData);
        native.InitializeWalkingAnimation();
        const int activeGroup = 0xcc2d, scrollMode = 0xcd00, loadFlags = 0xcc05;
        native[activeGroup] = (byte)room.Group;
        native[scrollMode] = 1;
        var streams = NativeObjectStreamDatabase.For(rooms.AssetRoot);
        // Ages checkSkipPointer gates the nested enemy stream on wcc05.
        if (streams.PointerLoadMask != 0) native[loadFlags] = rooms.RuntimeState.ReadField("wcc05");
        native.ParseObjectAddress(streams.Root(room.Group, room.Id));
        native.AdvanceParts();
        native.AdvanceInteractions(entities.FrameCounter);

        const int partBase = 0xd0c0, stride = 0x100, state = 4, counter = 6, hit = 0x2a;
        const int attack = 1, textActive = 0xcba0, textId = 0xcba2, dictionaryBias = 0x400;
        const int mysteryHit = 0x9a, textCounter = 0x16;
        int slot = partBase + entities.PartSlots.RequireIndex(owl) * stride;
        int seeds = inventory.MysterySeeds;
        int ammo = rooms.RuntimeState.FieldAddress("wNumEmberSeeds", mysteryIndex);
        var sounds = root._sound.AttachPlayRequestAudit();
        native.ClearSounds();
        bool sparkled = false;
        for (int tick = 0; tick < 120 && !text.IsOpen; tick++)
        {
            string[] keys = tick == 0 ? ["attack"] : [];
            app.StepLogicalUpdates(1, Vector2.Zero, held: keys, pressed: keys);
            native.UpdateLinkItems(entities.FrameCounter, tick == 0 ? attack : 0, interactions: true, parts: true);
            if (native[textActive] == 0) native.CheckEnemyAndPartCollisions();
            if (tick == 0)
                FailIf(native[slot + hit] != mysteryHit || owl.State != OwlStatueState.Idle,
                    $"{game} owl slot ${slot:x4} must receive a pending Mystery Seed hit on attack, got ${native[slot+hit]:x2}.");
            sparkled |= entities.Entities<InteractionSparkleEffect>().Any();
            FailIf(!entities.PartSlots.NativeEnabledKnown(entities.PartSlots.RequireIndex(owl)) ||
                rooms.RuntimeState.ReadWramByte(slot) != native[slot] ||
                owl.NativeSubId != native[slot + 2] || owl.NativeState != native[slot + state],
                $"{game}: owl update {tick}: native enabled/identity/state differs.");
            FailIf(inventory.MysterySeeds != native.ReadNativeByte(ammo) ||
                text.IsOpen != (native[textActive] != 0) || owl.Counter != native[slot + counter],
                $"{game} owl update {tick}: port {owl.State}/{owl.Counter}, ROM {native[slot + state]}/{native[slot + counter]}, text {text.IsOpen}/{native[textActive]}, seeds {inventory.MysterySeeds}/{native.ReadNativeByte(ammo)}.");
            FailIf(sounds.Requests.Count(cue => cue == SoundId.SndMysterySeed) != native.Sounds.Count(cue => cue == SoundId.SndMysterySeed),
                $"{game} owl update {tick}: Mystery Seed sound timing differs from ROM.");
        }
        FailIf(!sparkled || !sounds.Requests.Contains(SoundId.SndMysterySeed) ||
            inventory.MysterySeeds != seeds - 1 || owl.State != OwlStatueState.Speaking ||
            owl.Counter != textCounter || !text.IsOpen || native.Word(textId) - dictionaryBias != hint ||
            text.SourceTextId != hint || text.CurrentMessage != message,
            $"{game} Mystery Seed must wake the owl and show TX_{hint:x4}. Port {text.SourceTextId:x4} '{text.CurrentMessage}', ROM ${native.Word(textId):x4}.");
    }
}
