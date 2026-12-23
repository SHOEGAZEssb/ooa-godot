
namespace Oracles;

/// <summary>Drives the real application loop with explicit host samples.</summary>
internal sealed class ApplicationValidationFixture(GameRoot root, Action? updateObserver = null)
{
    // Share only the boot tables. The toggle tiles hold an Image, so the
    // resource owner must not outlive the application hosting this fixture.
    private AgesRoomSessionResources? _roomResources;
    internal long UpdateCount => root.ApplicationUpdates.UpdateCount;
    internal double Remainder => root.ApplicationUpdates.Remainder;

    internal void Capture(string[] held, string[] pressed, Vector2 movement)
    {
        // synthetic movement supplies the same D-pad bits as a physical host.
        var keys = new System.Collections.Generic.List<string>(held);
        if (movement.X > 0) keys.Add("move_right");
        if (movement.X < 0) keys.Add("move_left");
        if (movement.Y > 0) keys.Add("move_down");
        if (movement.Y < 0) keys.Add("move_up");
        root.ApplicationInput.CaptureSample(keys, pressed, movement);
    }

    internal int Advance(double elapsed, Action? afterUpdate = null)
    {
        if (afterUpdate is null && updateObserver is null)
            return root.ApplicationUpdates.Advance(elapsed, root.AdvanceApplicationUpdate);
        return root.ApplicationUpdates.Advance(elapsed, () =>
        {
            root.AdvanceApplicationUpdate();
            updateObserver?.Invoke();
            afterUpdate?.Invoke();
        });
    }

    /// <summary>Drive complete game updates; frontend-only visits are host updates.</summary>
    internal void Step(int updates, Vector2 movement,
        string[]? held = null, string[]? pressed = null, bool batched = false,
        Action? afterUpdate = null)
    {
        if (root._gameplaySession is null)
            StepHostUpdates(updates, movement, held, pressed, batched, afterUpdate);
        else
            StepLogicalUpdates(updates, movement, held, pressed, batched, afterUpdate);
    }

    /// <summary>Drive exactly the requested number of host visits, including graphics continuations.</summary>
    internal void StepHostUpdates(int updates, Vector2 movement,
        string[]? held = null, string[]? pressed = null, bool batched = false,
        Action? afterUpdate = null)
    {
        Capture(held ?? [], pressed ?? [], movement);
        if (batched)
            Advance(updates / 60.0, afterUpdate);
        else
            for (int update = 0; update < updates; update++)
                Advance(1.0 / 60.0, afterUpdate);
    }

    /// <summary>Observe completed logical visits, not the intervening VBlanks.</summary>
    internal void StepLogicalUpdates(int updates, Vector2 movement, string[]? held = null,
        string[]? pressed = null, bool batched = false, Action? afterUpdate = null)
    {
        if (root._gameplaySession is not { ObjectPassSuspended: false } session)
            throw new InvalidOperationException("The first logical visit must begin outside a continuation.");
        Capture(held ?? [], pressed ?? [], movement);
        int completed = 0, continuations = 0;
        byte? continuationPlaytime = null;
        void Observe()
        {
            byte playtime = session.Rooms.SaveData.ReadField("wPlaytimeCounter");
            if (continuationPlaytime is byte expected && playtime != expected)
                throw new InvalidOperationException("An object continuation advanced the logical game clock.");
            if (session.ObjectPassSuspended)
            {
                if (++continuations > ObjectSlotPool.Capacity)
                    throw new InvalidOperationException("The logical visit did not finish its continuations.");
                continuationPlaytime = playtime;
                return;
            }
            continuations = 0;
            continuationPlaytime = null;
            completed++;
            afterUpdate?.Invoke();
        }
        if (batched && updates > 0) Advance(updates * FixedUpdateClock.UpdateDelta, Observe);
        while (completed < updates) Advance(FixedUpdateClock.UpdateDelta, Observe);
    }

    internal void ResetGameplay()
    {
        OracleSaveData save = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        // retail gameplay follows file naming. Individual name scenarios may
        // override this valid one-to-five-character name after initialization.
        save.SetLinkName("Link");
        root.InitializeTransientSession(save, _roomResources ??= new());
    }
}
