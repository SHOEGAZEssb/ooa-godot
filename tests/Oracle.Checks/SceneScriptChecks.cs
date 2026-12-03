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
