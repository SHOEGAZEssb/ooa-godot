namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSeasonsTickTockRom()
    {
        foreach (bool batched in BothRomHostSchedules)
            ReplayTickTockTrade(batched);
    }

    private void ReplayTickTockTrade(bool batched)
    {
        const int group = 3, room = 0x83, exterior = 0xd7, approach = 0x53;
        const int slot = 2, page = 0xd200, interaction = page + 0x40, id = 0x3f, fixedFacing = 0x80;
        const int subid = 0x42, var03 = 0x43, counter = 0x46, animationCounter = 0x60, radiusY = 0x66, radiusX = 0x67;
        const int activeGroup = 0xcc49, activeRoom = 0xcc4c, scrollMode = 0xcd00;
        const int flags = 0xc883, traded = 0x40, disabled = 0xcca4, menuDisabled = 0xcc02;
        const int tradeFlags = 0xc69a, tradeMask = 2, tradeItem = 0xc6bc, woodenBird = 9, engineGrease = 10;
        const int textActive = 0xcba0, textIndex = 0xcba2, textOffset = 0x400, textOption = 0xcba5;
        const int greeting = 0x0b43, offer = 0x0b44, accepted = 0x0b45, repeat = 0x0b46, refused = 0x0b47, reward = 0x0064;
        const int settleUpdates = 8, timeout = 180, yes = 0, no = 1;
        const int poseUpdates = 32, noOfferUpdates = 40, actorId = 0x41, talkX = 0x38, talkY = 0x43;
        var root = StartSeasonsAfterImpa(batched);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            int update = 0;
            BraceletRom Enter(bool throughDoor = false)
            {
                if (throughDoor)
                {
                    // warpSource75e3: $43 is the shop door. $14 leads to the separate secret cave.
                    s.LoadRoom(exterior, 0);
                    s.Link.WarpTo(PackedPosition(approach));
                    for (int i = 0; i < timeout && !s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Up);
                    for (int i = 0; i < timeout && s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Zero);
                    FailIf(s.Rooms.ActiveGroup != group || s.RoomId != room || s.Transitions.IsTransitioning,
                        "Seasons $0:$d7 door $43 must lead to Tick Tock in $3:$83.");
                }
                else s.LoadRoom(room, 0, group: group);

                // Stage Link just below the tall collision box. The A-button probe must reach it.
                s.Link.WarpTo(new(talkX, talkY));
                s.Link.Face(Vector2I.Up);
                var native = new BraceletRom(s.Room, s.Link.Position, ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                native.LoadSave(s.Save);
                native.SetNativeByte(activeGroup, group);
                native.SetNativeByte(activeRoom, room);
                native.SetNativeByte(scrollMode, 1);
                native.InitializeWalkingAnimation();
                native.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
                FailIf(native[page + actorId] != id || native[page + subid] != fixedFacing ||
                    s.Entities.InteractionSlots.Resolve(slot) is not NativeNpcRoomEntity { Npc.Record.Id: id, Npc.Record.SubId: fixedFacing },
                    "Seasons $3:$83 expected Tick Tock $3f:$80 in slot 2.");
                update = 0;
                return native;
            }

            var rom = Enter();
            void Step(int count = 1, bool talk = false)
            {
                string[] buttons = talk ? ["attack"] : [];
                app.Step(count, Vector2.Zero, buttons, buttons, batched, () =>
                {
                    rom.UpdateLinkItems(s.FrameCounter, talk ? 1 : 0, interactions: true);
                    string at = $"Seasons $3:$83 $3f:$80 update {++update} batch={batched}";
                    var npc = (NativeNpcRoomEntity)s.Entities.InteractionSlots.Resolve(slot)!;
                    int menu = s.Memory.ReadField("wMenuDisabled"), mask = s.Memory.ReadField("wDisabledObjects");
                    FailIf(npc.ReadByte(counter) != rom[page + counter] || menu != rom.ReadNativeByte(menuDisabled) ||
                        mask != rom.ReadNativeByte(disabled),
                        $"{at} wait {npc.ReadByte(counter)}/{rom[page + counter]}, menu ${menu:x2}/${rom.ReadNativeByte(menuDisabled):x2}, input ${mask:x2}/${rom.ReadNativeByte(disabled):x2}.");
                    int? trade = (rom.ReadNativeByte(tradeFlags) & tradeMask) != 0 ? rom.ReadNativeByte(tradeItem) : null;
                    FailIf(s.Save.GetRoomFlags(group, room) != rom.ReadNativeByte(flags) || s.Inventory.ObtainedTradeItem != trade,
                        $"{at} flags ${s.Save.GetRoomFlags(group, room):x2}/${rom.ReadNativeByte(flags):x2}, trade {s.Inventory.ObtainedTradeItem}/{trade}.");
                    int text = rom.ReadNativeByte(textIndex) + (rom.ReadNativeByte(textIndex + 1) << 8) - textOffset;
                    FailIf(s.Dialogue.IsOpen != (rom.ReadNativeByte(textActive) != 0) || s.Dialogue.IsOpen && s.Dialogue.SourceTextId != text,
                        $"{at} text {s.Dialogue.IsOpen} TX_{s.Dialogue.SourceTextId:x4}/{rom.ReadNativeByte(textActive)} TX_{text:x4}.");
                });
            }

            // Supply textbox dismissal and the selected option to both object passes.
            void Text(int expected, int? choice = null)
            {
                for (int i = 0; i < timeout && !s.Dialogue.IsOpen; i++) Step();
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != expected,
                    $"Tick Tock expected TX_{expected:x4}, got {s.Dialogue.IsOpen} TX_{s.Dialogue.SourceTextId:x4}.");
                if (choice.HasValue)
                {
                    s.Dialogue.SubmitChoiceForValidation(choice.Value);
                    rom.SetNativeByte(textOption, (byte)choice.Value);
                }
                else s.Dialogue.Close();
                rom.SetNativeByte(textActive, 0);
            }

            Step(settleUpdates);
            var actor = (NativeNpcRoomEntity)s.Entities.InteractionSlots.Resolve(slot)!;
            foreach (int offset in new[] { subid, var03, radiusY, radiusX })
                FailIf(actor.ReadByte(offset) != rom[page + offset],
                    $"Tick Tock byte ${offset:x2} port ${actor.ReadByte(offset):x2}/ROM ${rom[page + offset]:x2}.");
            FailIf(actor.Npc.Record.CanFace || !actor.Npc.ScriptButtonSensitive || actor.ReadByte(var03) != fixedFacing,
                "Tick Tock must keep the original $80 facing flag and register for A-button input.");

            // Load the native interactionData and objectGfxHeaderTable entries at
            // $3f:6424 and $3f:5afb, normalizing the sheet to VRAM tile zero.
            const int recordSize = 3, properties = 0xfe424 + recordSize * id, gfxHeaders = 0xfdafb;
            const int paletteLoader = 0x04e7, npcPalettes = 0x0f, decompress = 0x064e, tileCount = 32, vramPage = 0x80;
            var bytes = ValidationRom.LoadCleanUs(OracleGame.Seasons).Span;
            int gfx = gfxHeaders + recordSize * bytes[properties];
            var graphics = new LinkCollisionRom(game: OracleGame.Seasons);
            graphics.Call(paletteLoader, bank: 0, accumulator: npcPalettes);
            graphics.Call(decompress, speed: tileCount - 1, angle: bytes[gfx], bank: 0, objectPage: vramPage,
                objectOffset: 0, dataAddress: (bytes[gfx + 1] << 8) | bytes[gfx + 2], restoresBank: false);
            var frames = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "_scriptAnimation");
            foreach (int pose in new[] { 0, 1 })
            {
                if (pose != 0) Step(poseUpdates);
                FailIf(actor.Npc.CurrentAnimationFrame != pose || actor.Npc.CurrentAnimationCounter != rom[page + animationCounter],
                    $"Tick Tock expected pose {pose}, got {actor.Npc.CurrentAnimationFrame}.");
                CompareSeasonsInteractionPixels(rom, graphics, frames[pose].Texture, frames[pose].Offset, interaction,
                    $"Seasons $3f:$80 pose {pose}", tileBase: bytes[properties + 1]);
            }

            Step(talk: true);
            Text(greeting);
            Step(noOfferUpdates);
            FailIf(s.Dialogue.IsOpen || s.Inventory.ObtainedTradeItem != null || s.Save.HasRoomFlag(group, room, traded),
                "Tick Tock must wait for the Wooden Bird.");

            s.Inventory.GiveTreasure(TreasureId.TradeItem, woodenBird);
            rom = Enter();
            Step(settleUpdates);
            Step(talk: true);
            Text(greeting);
            Text(offer, no);
            Text(refused);
            Step(settleUpdates);
            FailIf(s.Inventory.ObtainedTradeItem != woodenBird || s.Save.HasRoomFlag(group, room, traded) ||
                s.Memory.ReadField("wDisabledObjects") != 0, "Refusal must return control and keep the Wooden Bird.");

            Step(talk: true);
            Text(offer, yes);
            Text(accepted);
            Text(reward);
            for (int i = 0; i < timeout && !s.Save.HasRoomFlag(group, room, traded); i++) Step();
            Step(settleUpdates);
            FailIf(s.Inventory.ObtainedTradeItem != engineGrease || !s.Save.HasRoomFlag(group, room, traded) ||
                s.Memory.ReadField("wDisabledObjects") != 0, "Tick Tock must give Engine Grease, set flag $40 and release control.");
            Step(talk: true);
            Text(repeat);
            Step(settleUpdates);
            rom = Enter(throughDoor: true);
            Step(settleUpdates);
            Step(talk: true);
            Text(repeat);
        }
        finally { root.Free(); }
    }
}
