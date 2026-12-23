namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateAgesTimeWarpGraphicsContinuation()
    {
        WithGameplayCheckpoint(OracleGame.Ages, (root, batched) =>
        {
            var session = root._gameplaySession!;
            var transitions = (AgesRoomTransitionController)session.Transitions;
            var rooms = session.Rooms;
            var world = session.Entities;
            var player = root._scene.Player;
            // Room 1:54 places three original Octoroks from its object
            // stream; the opposite era contains no ordinary enemy list.
            root.LoadDebugRoom(0, 0x54);
            world.Clear();
            var destination = rooms.GetRoom(1, 0x54);
            var landing = new TimeWarpLandingDatabase();
            var point = Enumerable.Range(1, 6).SelectMany(y => Enumerable.Range(1, 8)
                .Select(x => new Vector2(x * 16 + 8, y * 16 + 8)))
                .First(p => !rooms.CurrentRoom.IsSolid(p) && landing.CanStandOnTile(destination, p, false));
            player.WarpTo(point);
            int headers = rooms.RuntimeState.FieldAddress("wLoadedObjectGfx");
            for (int i = 0; i < 16; i++) rooms.RuntimeState.SetWramByte(headers + i, 0);
            transitions.ApplyHarpTimeWarp(player, player.Position);
            var app = new ApplicationValidationFixture(root);
            for (int frame = 0; frame < 600 && !transitions.TransitionObjectPassSuspended; frame++)
                app.StepHostUpdates(1, Vector2.Zero, batched: batched);
            FailIf(!session.ObjectPassSuspended || !transitions.TransitionObjectPassSuspended || rooms.ActiveGroup != 1,
                $"Cold destination enemy must suspend actual Ages timewarp pass; phase {transitions.TimeWarpPhaseName}, " +
                $"group {rooms.ActiveGroup}, Octoroks {world.Entities<OctorokCharacter>().Count}, pending {transitions.TransitionObjectPassSuspended}, " +
                $"session pending {session.ObjectPassSuspended}.");
            byte clock = rooms.SaveData.ReadField("wPlaytimeCounter");
            int phaseFrame = transitions.TimeWarpPhaseFrame;
            Vector2 linkPosition = player.PrecisePosition;
            int transfers = 0;
            while (session.ObjectPassSuspended && transfers++ < ObjectSlotPool.Capacity)
            {
                app.StepHostUpdates(1, Vector2.Zero, batched: batched);
                FailIf(rooms.SaveData.ReadField("wPlaytimeCounter") != clock ||
                    transitions.TimeWarpPhaseFrame != phaseFrame || player.PrecisePosition != linkPosition,
                    "Timewarp graphics continuation must not repeat Link, phase logic or main-thread clock.");
            }
            byte header = EnemyDefinitionDatabase.For(rooms.AssetRoot).GraphicsHeader(EnemyId.Octorok);
            FailIf(session.ObjectPassSuspended || transfers == 0 || !Enumerable.Range(0, 8)
                .Any(slot => rooms.RuntimeState.ReadWramByte(headers + slot * 2) == header),
                "The actual timewarp continuation must finish the native Octorok header transfer.");
            app.StepHostUpdates(1, Vector2.Zero, batched: batched);
            FailIf(rooms.SaveData.ReadField("wPlaytimeCounter") != unchecked((byte)(clock + 1)),
                "The first following logical timewarp update must advance the clock once.");
        });
    }
}
