namespace Oracles;

// INTERAC_INTRO_SPRITE $75, subid $00. The interaction owns the animation
// clock while the shared interpreter runs the original coordinate and wait script.
internal sealed class SeasonsIntroRider : CutsceneCommandHost
{
    private readonly CutsceneCommandRunner _script;
    internal int Y { get; private set; }
    internal int X { get; private set; }
    internal int Animation { get; private set; }
    internal int AnimationClock { get; private set; }
    internal readonly record struct Pose(int Y, int X, int Animation, int AnimationClock);
    internal Pose? DisplayedPose { get; private set; }
    public override void ScriptEnded() { } // AdvanceFrame deactivates the rider on scriptend.
    public override bool DialogueOpen => false;
    public override bool HasActorBinding(CutsceneActorId actor) => actor.Value == "Self";

    internal SeasonsIntroRider()
    {
        _script = new CutsceneCommandRunner(this);
        _script.Start(CutsceneCommandCatalog.Load(SeasonsGameContent.AssetRoot + "intro/rider_commands.tsv"));
    }

    internal void Update()
    {
        // VBlank uploads the previous object's OAM before the script and animator run.
        DisplayedPose = _script.Active ? new(Y, X, Animation, AnimationClock) : null;
        if (!_script.Active) return;
        _script.AdvanceFrame();
        AnimationClock++;
    }

    public override void SetActorCoordinates(string actor, int y, int x) => (Y, X) = (y, x);
    public override void SetActorAnimation(string actor, int animation, string encodedAnimation)
    {
        Animation = animation;
        AnimationClock = 0;
    }
}
