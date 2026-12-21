
namespace Oracles;

/// <summary>
/// Screen-space presentation for CUTSCENE_PREGAME_INTRO. Link and the two
/// INTERAC_SPARKLE objects are composed from their imported graphics, OAM,
/// palette, animation, and unsigned object-coordinate records.
/// </summary>
public partial class NewGameIntroScreen : Node2D
{
    internal string AssetRoot { get; set; } = string.Empty;
    private const int DialogueZIndex = 2;
    private CutsceneSpriteRenderer _renderer = null!;
    private NewGameIntroRecord _record;
    private ObjectSpriteFrame[] _linkSpin = null!;
    private ObjectSpriteFrame[] _linkVanish = null!;
    private ObjectSpriteFrame[] _orbDescend = null!;
    private ObjectSpriteFrame[] _orbVanish = null!;
    private int _clock;
    private int _linkZ;
    private int _spinClock;
    private int _orbClock;
    private int _stageFrame;
    private bool _vanishing;
    private bool _linkVisible = true;
    internal PregameObjectPose DisplayedObjects { get; private set; }
    internal bool LinkVisible => _linkVisible;
    internal int LinkZ => _linkZ;
    internal ObjectSpriteFrame LinkFrame => _vanishing
        ? AnimationFrame(_linkVanish, _stageFrame, -1)
        : AnimationFrame(_linkSpin, _spinClock, 0);
    internal ObjectSpriteFrame OrbFrame => _vanishing
        ? AnimationFrame(_orbVanish, _stageFrame, 2)
        : AnimationFrame(_orbDescend, _orbClock, 0);
    internal bool OrbVisible => _vanishing
        ? _stageFrame < _record.VanishDurations[0] + _record.VanishDurations[1] +
            _record.VanishDurations[2] + 1 && (_stageFrame == 0 || (_clock & 1) == 0)
        : _linkVisible && (_clock & 1) == 0;
    internal PregameObjectPose PendingObjects => new(
        _linkZ, _linkVisible ? LinkFrame : null, OrbVisible ? OrbFrame : null);

    public DialogueBox Dialogue { get; private set; } = null!;
    internal bool DeferPreparation { get; set; }
    internal bool ResourcesPrepared { get; private set; }
    internal NewGameIntroRecord Record => _record;

    public override void _Ready()
    {
        if (!DeferPreparation)
            foreach (bool _ in PrepareResources()) { }
    }

    internal IEnumerable<bool> PrepareResources()
    {
        if (ResourcesPrepared) yield break;
        var database = NewGameIntroDatabase.For(AssetRoot);
        _record = database.Record;
        _linkSpin = database.SpriteFrames("link-spin");
        _linkVanish = database.SpriteFrames("link-vanish");
        _orbDescend = database.SpriteFrames("orb-descend");
        _orbVanish = database.SpriteFrames("orb-vanish");
        // the pregame objects use the same GBA-mode palette upload as the
        // title and file select; the imported sprite cells supply RGB5.
        Material = FrontendPaletteMaterial.Create();
        yield return false;
        _renderer = new CutsceneSpriteRenderer(AssetRoot);
        Dialogue = new DialogueBox
        {
            AssetRoot = AssetRoot,
            Name = "IntroDialogue",
            ZIndex = DialogueZIndex,
            Visible = false
        };
        Dialogue.PrepareResources(AssetRoot);
        AddChild(Dialogue);
        yield return false;
        // build every imported OAM cell before the screen is presented. Retain
        // this renderer so file selection and first-draw never recreate them.
        foreach (ObjectSpriteFrame[] animation in new[] { _linkSpin, _linkVanish, _orbDescend, _orbVanish })
        foreach (ObjectSpriteFrame frame in animation)
        {
            foreach (ObjectSpritePart part in frame.Parts)
                _renderer.CellTexture(frame, part);
            yield return false;
        }
        ResourcesPrepared = true;
        QueueRedraw();
    }

    internal void ShowDialogue() =>
        Dialogue.ShowMessage(_record.Text, 0, _record.TextPosition);

    internal void SetAnimation(
        int clock,
        int linkZ,
        int spinClock,
        int orbClock,
        int stageFrame,
        bool vanishing,
        bool linkVisible)
    {
        _clock = clock;
        _linkZ = linkZ;
        _spinClock = spinClock;
        _orbClock = orbClock;
        _stageFrame = stageFrame;
        _vanishing = vanishing;
        _linkVisible = linkVisible;
    }

    internal void PublishObjects()
    {
        DisplayedObjects = PendingObjects;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!ResourcesPrepared) return;
        DrawRect(new Rect2(0, 0, 160, 144), Colors.Black);

        var pose = DisplayedObjects;
        int z = pose.Z;
        int objectY = (_record.LinkY + 0x10 + z) & 0xff;
        int objectX = _record.LinkX & 0xff;

        if (pose.Link is { } link)
            _renderer.DrawScreenFrame(this, link, objectY, objectX);

        // priority $80 puts both INTERAC_SPARKLE subids over Link's priority
        // $81. Their even-update flicker exposes Link on alternating frames,
        // which makes him appear contained within the orb.
        // Initialization sets visible unconditionally. Subid $06 is deleted
        // as soon as Link signals $07, before the handler clears Link next tick.
        if (pose.Orb is { } orb)
            _renderer.DrawScreenFrame(this, orb, objectY, objectX);
    }


    private static ObjectSpriteFrame AnimationFrame(
        ObjectSpriteFrame[] frames,
        int clock,
        int loopStart)
    {
        int remaining = Math.Max(0, clock);
        int index = 0;
        while (remaining >= frames[index].Duration)
        {
            remaining -= frames[index].Duration;
            index++;
            if (index >= frames.Length)
            {
                if (loopStart < 0)
                    return frames[^1];
                index = loopStart;
            }
        }
        return frames[index];
    }

    internal static int LinkZForValidation(
        int clock,
        int descendFrames,
        int[] descendDeltas,
        int[] hoverDeltas)
    {
        int z = 0;
        for (int frame = 8; frame <= clock; frame += 8)
        {
            int[] deltas = frame <= descendFrames ? descendDeltas : hoverDeltas;
            z = (z + deltas[(frame & 0x38) >> 3]) & 0xff;
        }
        return z;
    }

    internal static int FirstVisibleLinkFrameForValidation(
        int rawY,
        int descendFrames,
        int[] descendDeltas,
        int[] hoverDeltas,
        int oamY = 0x08)
    {
        for (int frame = 0; frame < 0x1000; frame++)
        {
            int z = LinkZForValidation(
                frame, descendFrames, descendDeltas, hoverDeltas);
            if (((rawY + 0x10 + z + oamY) & 0xff) < 0xa0)
                return frame;
        }
        throw new InvalidOperationException("Link never entered the visible OAM range.");
    }

}

internal readonly record struct PregameObjectPose(
    int Z, ObjectSpriteFrame? Link, ObjectSpriteFrame? Orb);
