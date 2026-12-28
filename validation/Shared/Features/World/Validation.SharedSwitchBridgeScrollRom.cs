namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedSwitchBridgeScrollRom()
    {
        WithGameplayCheckpoint(OracleGame.Ages, CheckSwitchBridgeScroll);
        WithGameplayCheckpoint(OracleGame.Seasons, CheckSwitchBridgeScroll);
    }

    private static void CheckSwitchBridgeScroll(FrontendValidationRoot root, bool batched)
    {
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        var game = rooms.SaveData.Game;
        bool ages = game == OracleGame.Ages;
        byte destination = ages ? (byte)0x54 : (byte)0x56;
        var direction = ages ? Vector2I.Down : Vector2I.Left;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        rooms.SaveData.SetRoomFlag(0, destination, 0x40, false);
        if (ages) root.LoadDebugRoom(0, 0x44);
        else
        {
            root._seasonsGameplay!.Inventory.AssignAnimalCompanion(0x0b);
            root._seasonsGameplay.LoadRoom(0x57, 1);
        }
        link.WarpTo(ages ? new(136, 121) : new(6, 72));
        link.Face(direction);
        var native = new BraceletRom(rooms.CurrentRoom, link.Position, ages ? 2 : 3, 0xff, game: game);
        native.LoadSave(rooms.SaveData);
        if (ages) native[0xcc05] = 2;
        else native.SetNativeByte(0xcc4e, 1);
        native.GeneratePlacementBuffer();
        native.ParseObjectAddress(ages ? 0x5b5f : 0x6741);
        for (int tick = 0; tick < 8 && !session.Transitions.ScrollActive; tick++) app.Step(1, direction);
        string route = $"{game} bridge $0:${destination:x2}, batch={batched}";
        FailIf(!session.Transitions.ScrollActive || rooms.CurrentRoom.Id != destination ||
            !entities.OutgoingEntities<Node2D>().Any() || entities.InteractionSlots.Resolve(2) is not OverworldSwitchBridge ||
            entities.PartSlots.Resolve(0) != null, $"{route}: expected outgoing actors and pending bridge at {link.Position}.");

        native.BeginScroll();
        native[0xcc30] = destination;
        native[0xcd02] = (byte)(ages ? 2 : 3);
        native.GeneratePlacementBuffer();
        native.ParseObjectAddress(ages ? 0x5ba4 : 0x6734);
        int last = session.Transitions.ScrollTotalFrames, update = 0;
        app.Step(last + 2, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            if (++update == last + 1)
            {
                native.FinishScroll();
                native[0xcd00] = 1;
            }
            native.AdvanceParts();
            native.AdvanceInteractions(entities.FrameCounter);
            var button = entities.PartSlots.Resolve(0) as DungeonSwitchRoomEntity;
            FailIf(session.Transitions.ScrollActive != (update < last) || native[0xd244] != 1 ||
                rooms.RuntimeState.ReadWramByte(0xd244) != native[0xd244] || native[0xd0c1] != 5 ||
                button == null || SomariaPrivate<bool>(button, "_initialized") != (native[0xd0c4] != 0) ||
                button.Position != new Vector2(native[0xd0cd], native[0xd0cb]),
                $"{route} update {update}: INTERAC $6b state {native[0xd244]}, PART ${native[0xd0c1]:x2} state {native[0xd0c4]}.");
        });
    }
}
