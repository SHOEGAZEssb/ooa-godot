using Oracle.Core;

internal static class SceneScriptChecks
{
    internal static void Verify()
    {
        const ushort text = 0x05d4;
        var program = new SceneProgram(
            new(SceneOp.AwaitSignal, Signal: SceneSignal.EncounterFinished),
            new(SceneOp.AwaitOutside, Bounds: new(0x14, 0x22, 0x84, 0x54)),
            new(SceneOp.WaitFrames, Value: 2),
            new(SceneOp.ShowText, Value: text),
            new(SceneOp.End));
        var scene = new SceneScript(program);
        var other = new SceneScript(program);
        var inside = new WalkingPosition(0x1400, 0x2200);
        var atExclusiveEdge = new WalkingPosition(0x9800, 0x2200);
        for (var tick = 0; tick < 10; tick++)
            scene.Tick(SceneSignal.None, atExclusiveEdge);
        Require(scene.Text is null && !scene.Complete, "The scene must wait for its host signal.");
        scene.Tick(SceneSignal.EncounterFinished, inside);
        for (var tick = 0; tick < 10; tick++)
            scene.Tick(SceneSignal.None, inside);
        Require(scene.Text is null, "The scene must not trigger while Link is inside inclusive bounds.");
        scene.Tick(SceneSignal.None, atExclusiveEdge);
        scene.Tick(SceneSignal.None, inside);
        scene.Tick(SceneSignal.None, inside);
        Require(scene.Text is null, "The wait must consume both of its updates before showing text.");
        scene.Tick(SceneSignal.None, inside);
        Require(scene.Text == text && other.Text is null && !other.Complete, "Two instances must have independent state.");
        for (var tick = 0; tick < 10; tick++)
            scene.Tick(SceneSignal.None, inside);
        Require(scene.Text == text && !scene.Complete, "Modal text must stop the script.");
        scene.CloseText();
        Require(scene.Text is null && !scene.Complete, "Closing text should leave the next update to end the script.");
        scene.Tick(SceneSignal.None, inside);
        scene.Tick(SceneSignal.None, inside);
        Require(scene.Complete, "The end instruction must be idempotent.");

        Reject(new SceneInstruction(SceneOp.ShowText, Value: text));
        Reject(new SceneInstruction(SceneOp.AwaitSignal), new SceneInstruction(SceneOp.End));
        Reject(new SceneInstruction(SceneOp.AwaitOutside, Bounds: new(250, 0, 8, 8)), new SceneInstruction(SceneOp.End));
        Reject(new SceneInstruction((SceneOp)255), new SceneInstruction(SceneOp.End));
        Reject(new SceneInstruction(SceneOp.BranchOnEnemyCount, Target: 2), new SceneInstruction(SceneOp.End));
        Reject(new SceneInstruction(SceneOp.Jump, Target: 2), new SceneInstruction(SceneOp.End));

        var branching = new SceneScript(new SceneProgram(
            new(SceneOp.BranchOnEnemyCount, Value: 1, Target: 2),
            new(SceneOp.Jump, Target: 0),
            new(SceneOp.ShowText, Value: text),
            new(SceneOp.End)));
        for (var tick = 0; tick < 10; tick++)
            branching.Tick(SceneSignal.None, inside, enemyCount: 2);
        Require(branching.Text is null, "A waiting branch must yield even when it jumps to itself.");
        branching.Tick(SceneSignal.None, inside, enemyCount: 1);
        Require(branching.Text is null, "Taking an enemy-count branch must yield before its target.");
        branching.Tick(SceneSignal.None, inside, enemyCount: 0);
        Require(branching.Text == text, "A branch must not resample the count after it is taken.");

        var effects = new List<(SceneEffect Effect, byte Value)>();
        var moves = 0;
        var gateScene = new SceneScript(new SceneProgram(
            new(SceneOp.ApplyEffect, Value: 1, Effect: SceneEffect.SetControlLock),
            new(SceneOp.WalkAxisPath),
            new(SceneOp.ApplyEffect, Effect: SceneEffect.StartRoomTileSequence),
            new(SceneOp.Yield),
            new(SceneOp.AwaitRoomFlags, Value: 0x80),
            new(SceneOp.ShowText, Value: text),
            new(SceneOp.ApplyEffect, Effect: SceneEffect.SetControlLock),
            new(SceneOp.End)),
            (effect, value) => effects.Add((effect, value)),
            slot => slot == 0 && ++moves == 2);
        gateScene.Tick(SceneSignal.None, inside);
        gateScene.Tick(SceneSignal.None, inside);
        Require(moves == 2 && effects.SequenceEqual([(SceneEffect.SetControlLock, (byte)1)]),
            "One movement update per gameplay tick must precede the gate effect.");
        gateScene.Tick(SceneSignal.None, inside);
        gateScene.Tick(SceneSignal.None, inside, roomFlags: 0x40);
        gateScene.Tick(SceneSignal.None, inside, roomFlags: 0x80);
        Require(effects.SequenceEqual([(SceneEffect.SetControlLock, (byte)1), (SceneEffect.StartRoomTileSequence, (byte)0)]) &&
            gateScene.Text is null, "Room effects run once and the matching flag consumes its update.");
        gateScene.Tick(SceneSignal.None, inside);
        Require(gateScene.Text == text && !gateScene.Complete, "The scene must show text before unlocking.");
        gateScene.CloseText();
        gateScene.Tick(SceneSignal.None, inside);
        Require(gateScene.Complete && effects.Last() == (SceneEffect.SetControlLock, (byte)0),
            "Unlock and End must run on the next gameplay update after the text closes.");

        var cueScene = new SceneScript(new SceneProgram(
            new(SceneOp.RequireSignal, Signal: SceneSignal.PlayerApproached | SceneSignal.BothActorsReady),
            new(SceneOp.ApplyEffect, Value: 7, Effect: SceneEffect.PublishCue),
            new(SceneOp.Yield),
            new(SceneOp.End)),
            (effect, value) => effects.Add((effect, value)));
        cueScene.Tick(SceneSignal.PlayerApproached, inside);
        Require(effects.Last() == (SceneEffect.SetControlLock, (byte)0), "All required signals must be present.");
        cueScene.Tick(SceneSignal.PlayerApproached | SceneSignal.BothActorsReady, inside);
        Require(effects.Last() == (SceneEffect.PublishCue, (byte)7) && !cueScene.Complete,
            "A satisfied immediate signal publishes its cue before yielding on that update.");
        cueScene.Tick(SceneSignal.None, inside);
        Require(cueScene.Complete, "The cue must release the program on the following update.");

        using var encoded = new MemoryStream();
        var serviceProgram = new SceneProgram(
            new(SceneOp.ShowChoice, Value: 0x3003),
            new(SceneOp.BranchOnChoice, Value: 0, Target: 3),
            new(SceneOp.Jump, Target: 6),
            new(SceneOp.BranchOnCondition, Value: 7, Target: 5),
            new(SceneOp.Jump, Target: 6),
            new(SceneOp.RunService, Value: 4),
            new(SceneOp.ShowText, Value: 0x3008),
            new(SceneOp.End));
        using (var output = new BinaryWriter(encoded, System.Text.Encoding.UTF8, leaveOpen: true))
            serviceProgram.Write(output);
        encoded.Position = 0;
        using var input = new BinaryReader(encoded);
        var serviceCalls = 0;
        var service = new SceneScript(SceneProgram.Read(input),
            runService: id => id == 4 && ++serviceCalls == 2, testCondition: id => id == 7);
        service.Tick(SceneSignal.None, inside);
        service.Tick(SceneSignal.None, inside);
        Require(service.Choice == 0x3003 && serviceCalls == 0, "A choice blocks the event until answered.");
        service.Choose(0);
        service.Tick(SceneSignal.None, inside);
        Require(service.Choice is null && serviceCalls == 1 && service.Text is null, "Taking the branch opens the selected service.");
        service.Tick(SceneSignal.None, inside);
        Require(serviceCalls == 2 && service.Text is null, "A closing service yields before resuming.");
        service.Tick(SceneSignal.None, inside);
        Require(service.Text == 0x3008, "Dialogue resumes after the service closes.");

        var admits = false;
        var condition = new SceneScript(new SceneProgram(
            new(SceneOp.AwaitCondition, Value: 12),
            new(SceneOp.ShowText, Value: text),
            new(SceneOp.End)),
            testCondition: id => id == 12 && admits);
        condition.Tick(SceneSignal.None, inside);
        Require(condition.Text is null, "A false host condition must yield.");
        admits = true;
        condition.Tick(SceneSignal.None, inside);
        Require(condition.Text == text, "A true host condition must advance on that same update.");
        Reject(new SceneInstruction(SceneOp.AwaitCondition, Value: 256), new SceneInstruction(SceneOp.End));

        static void Reject(params SceneInstruction[] commands)
        {
            try { _ = new SceneProgram(commands); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("The interpreter admitted invalid program data.");
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
