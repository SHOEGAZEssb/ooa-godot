namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedQueuedPuffAdmissionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0xa8);
                else root._seasonsGameplay!.DebugTravel(4, 0x23);
                var session = root._gameplaySession!;
                var entities = session.Entities;
                var player = root._scene.Player;
                player.WarpTo(new(40, 72));
                var app = new ApplicationValidationFixture(root);
                foreach (bool earlierSlot in new[] { false, true })
                {
                    entities.Clear();
                    // Occupy and release the lower page after allocating the parent.
                    IRoomEntity? filler = earlierSlot ? entities.TryCreateInteractionEntity(
                        new PuzzlePuffSpawn(new(72, 64), SoundId.MusNone)) : null;
                    var position = new Vector2(120, 72);
                    var parent = new QueuedPuffAdmissionProbe(position);
                    entities.AddEntity(parent);
                    int parentSlot = entities.InteractionSlots.RequireIndex(parent);
                    if (filler is not null) entities.RetireEntity(filler);
                    int puffSlot = earlierSlot ? parentSlot-1 : parentSlot+1;
                    int parentAddress = 0xd040 + parentSlot*256, puffAddress = 0xd040 + puffSlot*256;
                    var native = new BraceletRom(session.Rooms.CurrentRoom, player.PrecisePosition,
                        0, player.Inventory.ActiveRing, game: game);
                    native.LoadSave(session.Rooms.SaveData);
                    native[parentAddress] = 3;
                    native[parentAddress+1] = 0x60; // treasure.s: state1, spawnMode1.
                    native[parentAddress+4] = 1;
                    native[parentAddress+0x31] = 1;
                    native[parentAddress+11] = (byte)position.Y;
                    native[parentAddress+13] = (byte)position.X;
                    var sound = root._sound.AttachPlayRequestAudit();
                    for (int visit = 1; visit <= 22; visit++)
                    {
                        app.Step(1, Vector2.Zero, batched: batched);
                        native.AdvanceInteractions(entities.FrameCounter);
                        var child = entities.InteractionSlots.Resolve(puffSlot);
                        bool alive = native[puffAddress] != 0;
                        FailIf((child is not null) != alive,
                            $"{game}, earlier page={earlierSlot}, visit {visit}: INTERAC05 slot lifetime differs.");
                        if (child is not null)
                        {
                            var puff = (StationaryDebrisEffect)child.Node;
                            FailIf(native[puffAddress+1] != 5 || puff.Initialized != (native[puffAddress+4] == 1) ||
                                puff.Visible != ((native[puffAddress+0x1a]&0x80)!=0) ||
                                puff.CurrentParameter != native[puffAddress+0x21],
                                $"{game}, earlier page={earlierSlot}, visit {visit}: puff initialization, visibility or terminal frame differs.");
                        }
                        FailIf(!sound.Requests.SequenceEqual(native.Sounds),
                            $"{game}, earlier page={earlierSlot}, visit {visit}: source puff must sound only on its physical visit.");
                    }
                    FailIf(native[puffAddress] != 0 || entities.InteractionSlots.Resolve(puffSlot) is not null,
                        "Both puff paths must retire after the original terminal animation update.");
                }
            });
    }

    private sealed class QueuedPuffAdmissionProbe(Vector2 position) : INativeInteractionRoomEntity, IFixedRoomEntity
    {
        private bool _created;
        public Node2D? PresentationNode => null;
        public void SetTransitionDrawOffset(Vector2 offset) { }
        public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
        {
            if (_created) return;
            _created = true;
            spawns.Add(new PuzzlePuffSpawn(position, SoundId.SndPoof));
        }
    }
}
