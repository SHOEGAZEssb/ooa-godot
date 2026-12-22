namespace Oracles;

public sealed partial class ValidationRoot
{
    private static (LinkCollisionRom Graphics, int TileBase) LoadInteractionGraphics(OracleGame game, int id, int subId = 0)
    {
        // normalize the interactionData sheet to VRAM tile zero.
        bool ages = game == OracleGame.Ages;
        const int recordSize = 3;
        int graphicsTable = ages ? 0xfe426 : 0xfe424, gfxHeaders = ages ? 0xfda8a : 0xfdafb;
        int properties = graphicsTable + recordSize * id;
        int paletteLoader = ages ? 0x050b : 0x04e7, decompress = ages ? 0x0672 : 0x064e;
        const int npcPalettes = 0x0f, tileCount = 32, vramPage = 0x80;
        var bytes = ValidationRom.LoadCleanUs(game).Span;
        const int pointerMarker = 0x80, bankSize = 0x4000;
        if (bytes[properties + 1] == pointerMarker)
        {
            int pointer = bytes[properties] | bytes[properties + 2] << 8;
            properties = graphicsTable / bankSize * bankSize + pointer % bankSize + subId * recordSize;
        }
        int gfx = gfxHeaders + recordSize * bytes[properties];
        var graphics = new LinkCollisionRom(game: game);
        graphics.Call(paletteLoader, bank: 0, accumulator: npcPalettes);
        graphics.Call(decompress, speed: tileCount - 1, angle: bytes[gfx], bank: 0, objectPage: vramPage,
            objectOffset: 0, dataAddress: ((bytes[gfx + 1] & 0x7f) << 8) | bytes[gfx + 2], restoresBank: false);
        return (graphics, bytes[properties + 1] & ~pointerMarker);
    }

    private void ValidateSharedDisappearingPlatformsRom()
    {
        const int id = 0xa3, firstSlot = 2, rowBytes = 4;
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            bool ages = game == OracleGame.Ages;
            var (graphics, tileBase) = LoadInteractionGraphics(game, id);
            // Ages has no retail placement. Use one of each starting phase in $6:$68.
            // Seasons uses the twelve consecutive $02 rows at $11:741a in $6:$5d.
            byte[] stream = ages ? [0xf2, id, 0, 72, 152, id, 1, 72, 184, id, 2, 72, 72, 0xff]
                : ValidationRom.LoadCleanUs(game).Span.Slice(0x4741a, 2 + 12 * rowBytes).ToArray();
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var app = new ApplicationValidationFixture(root);
                var rooms = root._gameplaySession!.Rooms;
                var entities = root._gameplaySession.Entities;
                var player = root._scene.Player;
                foreach (bool ride in new[] { false, true })
                {
                    if (ages)
                    {
                        root.LoadDebugRoom(6, 0x68);
                        entities.Clear();
                        var factory = SomariaPrivate<IRoomEntityFactory>(entities, "_factory");
                        for (int i = 1; i < stream.Length - 1; i += rowBytes)
                        {
                            var row = new NativeObjectInstruction(i, i + rowBytes, 2, i == 1, 0, id, stream[i + 1],
                                stream[i + 2], stream[i + 3], 0, 0, 0, 0xff, "Ages $a3 fixture");
                            entities.AddEntity(factory.CreateStreamInteraction(row, rooms.CurrentRoom, EnemyPlacementContext.Unrestricted)!);
                        }
                    }
                    else root._seasonsGameplay!.DebugTravel(6, 0x5d);
                    var actors = entities.Entities<DisappearingPlatformRoomEntity>().OrderBy(entities.InteractionSlot).ToArray();
                    string context = $"{game} $a3 rider={ride} batch={batched}";
                    FailIf(actors.Length != (stream.Length - 2) / rowBytes, $"{context} got {actors.Length} platforms.");
                    Vector2 start = ride ? new(72, 57) : ages ? new(56, 41) : new(184, 89);
                    player.WarpTo(start);
                    var rom = new BraceletRom(rooms.CurrentRoom, start, 2, player.Inventory.ActiveRing, game: game);
                    rom.LoadSave(rooms.SaveData);
                    rom.InitializeWalkingAnimation();
                    rom.SetNativeByte(ages ? 0xcc2d : 0xcc49, 6);
                    rom.SetNativeByte(ages ? 0xcc2e : 0xcc4a, 1);
                    rom.SetResidentObjectGraphics(1, ages ? 0x72 : 0x57);
                    rom.ParseObjectStream(stream);
                    var sounds = root._sound.AttachPlayRequestAudit();
                    int tick = 0, release = 0;
                    bool supported = false;
                    void Compare()
                    {
                        tick++;
                        if (ride) rom.UpdateLinkItems(tick, tick <= 2 ? 0x10 : 0, interactions: true);
                        else rom.AdvanceInteractions(tick);
                        for (int i = 0; i < actors.Length; i++)
                        {
                            var actor = actors[i];
                            int slot = firstSlot + i, at = 0xd040 + slot * 0x100;
                            string label = $"{context} slot {slot} update {tick}";
                            FailIf(entities.InteractionSlot(actor) != slot || rom[at + 1] != id ||
                                actor.Position != new Vector2(rom[at + 13], rom[at + 11]) ||
                                actor.Phase != rom[at + 4] || actor.WaitCounter != rom[at + 6] ||
                                actor.Visible != ((rom[at + 0x1a] & 0x80) != 0) || actor.LinkRiding != (rom[at + 0x34] != 0),
                                $"{label} phase {actor.Phase}/{rom[at+4]}, wait {actor.WaitCounter}/{rom[at+6]}, " +
                                $"visible {actor.Visible}/${rom[at+0x1a]:x2}, riding {actor.LinkRiding}/{rom[at+0x34]}.");
                            if (tick == 1) CompareObjectPixels(game, rom, graphics, actor.CurrentTexture,
                                actor.CurrentDrawOffset, at, label, tileBase);
                        }
                        const int cue = SoundId.SndMysterySeed;
                        FailIf(sounds.RequestsFor(cue) != rom.Sounds.Count(value => value == cue),
                            $"{context} update {tick} appearance sound differs.");
                        if (!ride) return;
                        bool riding = rom.ReadNativeByte(ages ? 0xcc96 : 0xccb0) != 0;
                        Vector2 link = new(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f);
                        FailIf(player.PrecisePosition != link || entities.PlayerRidingObject != riding,
                            $"{context} update {tick} Link {player.PrecisePosition}/{link}, riding {entities.PlayerRidingObject}/{riding}.");
                        if (supported && !riding) release = tick;
                        supported = riding;
                    }
                    if (ride) app.Step(2, Vector2.Right, batched: batched, afterUpdate: Compare);
                    app.Step(ride ? 94 : 362, Vector2.Zero, batched: batched, afterUpdate: Compare);
                    FailIf(ride && release != 92, $"{context} expected release after the hidden edge, got {release}.");
                }
            });
        }
    }
}
