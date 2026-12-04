using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private sealed record EncounterVisual(Texture2D Patch, Texture2D[] Poses, Texture2D[] Observer,
        Dictionary<ushort, NativeTextbox> Text);

    private readonly Dictionary<LayoutAddress, EncounterVisual> _encounterVisuals = [];
    private NativeTextbox? _activeEncounterText;
    private EncounterOpeningCapture? _openingCheck;
    private byte _initialOpeningTile;
    private ContinuousRescueCapture? _continuityCheck;
    private EncounterObserverCapture? _observerCheck;
    private bool _showEncounterObserver;
    private RoomRevisitCapture? _revisitCheck;
    private bool _showEncounterRevisit;

    internal void EnableEncounterOpeningCheck(EncounterOpeningCapture capture, ContinuousRescueCapture? continuity,
        EncounterObserverCapture? observer, RoomRevisitCapture? revisit, bool showObserver, bool showRevisit)
    {
        if (_walk.OpeningEncounter is not { } opening || _admit(_walk.Room.Address) is not { } room)
            throw new InvalidOperationException("The selected room does not admit the opening fixture.");
        var tile = opening.Recipe.Tile;
        _initialOpeningTile = room.Layout.TileAt(tile & 15, tile >> 4);
        (_openingCheck, _continuityCheck, _observerCheck, _showEncounterObserver) = (capture, continuity, observer, showObserver);
        (_revisitCheck, _showEncounterRevisit) = (revisit, showRevisit);
        if (continuity is not null)
        {
            // The original connected route reaches the encounter after a two-unit hit.
            _walk.Vitality.QueueHit(new(0xfc, 0x0c, 1, 0, EnemyContact.Body));
            _walk.Vitality.BeginTick();
        }
    }

    private bool TickEncounterOpeningCheck()
    {
        if (_openingCheck is not { } capture)
            return false;
        try
        {
            if (_continuityCheck?.Complete == true && _revisitCheck is { } revisit)
            {
                _walk.Tick(revisit.Direction, revisit.Confirm ? ItemButtons.A : ItemButtons.None);
                revisit.VerifyTick(_walk);
                if (revisit.Complete)
                {
                    if (_showEncounterRevisit)
                    {
                        for (var age = 0; age < 360 && _walk.NpcText is { AwaitsInput: false } box; age++)
                            box.Tick(false, false, _walk.Frame + age);
                        _pose.SetFacing(_walk.Facing);
                        QueueRedraw();
                        GD.Print($"LOGICAL_ROOM_ENCOUNTER_REVISIT_ON_SCREEN {_walk.Room.Address}");
                    }
                    else
                        GetTree().Quit();
                    GD.Print($"LOGICAL_ROOM_ENCOUNTER_REVISIT_OK {_walk.Room.Address} frames={RoomRevisitCapture.Frames}");
                    SetPhysicsProcess(false);
                }
            }
            else if (capture.Complete && _continuityCheck is { } continuity)
            {
                var input = continuity.Input;
                _walk.Tick((DPad)(input & 0xf0), (input & 1) != 0);
                continuity.VerifyTick(_walk);
                _observerCheck?.VerifyTick(_walk.EncounterObserver);
                if (_showEncounterObserver && _walk.EncounterObserver is not null && _walk.EncounterVictoryText)
                {
                    AdmitEncounterText();
                    for (var age = 0; age < 360 && _activeEncounterText is { AwaitsInput: false } box; age++)
                        box.Tick(false, false, _walk.Frame + age);
                    _pose.SetFacing(_walk.Facing);
                    QueueRedraw();
                    SetPhysicsProcess(false);
                    GD.Print($"LOGICAL_ROOM_ENCOUNTER_OBSERVER_ON_SCREEN {_walk.Room.Address} pose={_walk.EncounterObserver.Pose}");
                    return true;
                }
                if (continuity.Complete)
                {
                    GD.Print($"LOGICAL_ROOM_ENCOUNTER_CONTINUOUS_OK {_walk.Room.Address} frames={ContinuousRescueCapture.Frames}");
                    if (_revisitCheck is null)
                    {
                        SetPhysicsProcess(false);
                        GetTree().Quit();
                    }
                }
            }
            else
            {
                _walk.Tick(capture.Direction);
                capture.VerifyTick(_walk, _initialOpeningTile);
                if (capture.Complete)
                {
                    GD.Print($"LOGICAL_ROOM_ENCOUNTER_OPENING_OK {_walk.Room.Address} frames={capture.Frames}");
                    if (_continuityCheck is null)
                    {
                        SetPhysicsProcess(false);
                        GetTree().Quit();
                    }
                }
            }
            if (_walk.EncounterText is not null)
                _walk.CloseEncounterText();
        }
        catch (Exception error)
        {
            GD.PushError(error.Message);
            SetPhysicsProcess(false);
            GetTree().Quit(1);
        }
        return true;
    }

    internal void EnableImportedEncounters(RoomEntryCatalog rooms, ActorMotion motion, BodyContact body,
        ItemDropRules drops, IReadOnlySet<byte> storyFlags, Func<LayoutAddress, Stream?> loadOpening,
        Func<LayoutAddress, Stream?> loadObserver, Func<LayoutAddress, ushort, Stream?> loadText, bool requireOpening)
    {
        _walk.EnableEncounterOpenings(Admit, motion, _roomRandom, body, drops, storyFlags);
        _walk.EnableVerticalWarpWalks(room => rooms.EdgeWarpsIn(room.Group, room.Index));
        if (requireOpening && _walk.OpeningEncounter is null)
            throw new InvalidDataException("The playable rescue requires the generated room encounter artwork and dialogue packs.");

        ScriptedEncounter? Admit(LayoutAddress room)
        {
            if (rooms.EncounterIn(room.Group, room.Index) is not { Opening: { } opening } recipe)
                return null;
            if (!_encounterVisuals.ContainsKey(room))
            {
                using var source = loadOpening(room);
                if (source is null)
                    return null;
                var art = EncounterOpeningArtwork.Read(source, room);
                Texture2D[] observer = [];
                if (recipe.Observer is not null)
                {
                    using var observerPack = loadObserver(room);
                    if (observerPack is null)
                        return null;
                    var observerArt = EncounterObserverArtwork.Read(observerPack, room);
                    observer = Enumerable.Range(0, observerArt.PoseCount)
                        .Select(index => MakeTexture(observerArt.Pose(index), EncounterObserverArtwork.SpriteSize, Image.Format.Rgba8))
                        .ToArray();
                }
                var lines = opening.Program.TextIds.Concat(recipe.Dialogue?.Program.TextIds ?? [])
                    .Concat(recipe.Aftermath?.Program.TextIds ?? []).Concat(recipe.Departure?.TextIds ?? []);
                var boxes = new Dictionary<ushort, NativeTextbox>();
                foreach (var line in lines.Distinct())
                {
                    using var box = loadText(room, line);
                    if (box is null)
                        return null;
                    boxes.Add(line, NativeTextbox.Read(box, (byte)line));
                }
                var poses = Enumerable.Range(0, art.PoseCount)
                    .Select(index => MakeTexture(art.Pose(index), EncounterOpeningArtwork.SpriteSize, Image.Format.Rgba8)).ToArray();
                _encounterVisuals.Add(room, new(MakeTexture(art.TilePatch, 16, Image.Format.Rgb8), poses, observer, boxes));
            }
            return recipe;
        }

        static Texture2D MakeTexture(ReadOnlySpan<byte> pixels, int size, Image.Format format)
        {
            using var image = Image.CreateFromData(size, size, false, format, pixels.ToArray());
            return ImageTexture.CreateFromImage(image);
        }
    }

    private bool TickEncounterText()
    {
        if (_activeEncounterText is not { } box)
            return false;
        var waiting = box.AwaitsInput;
        box.Tick(Input.IsActionJustPressed(ItemA) || Input.IsActionJustPressed(ItemB),
            Directions.Any(entry => Input.IsActionJustPressed(entry.Action)), _walk.Frame);
        if (!waiting && box.AwaitsInput)
            GD.Print($"LOGICAL_ROOM_ENCOUNTER_TEXT_WAITING {_walk.Room.Address} text={_walk.EncounterText:x4}");
        if (box.IsOpen)
            return false;
        _activeEncounterText = null;
        return true;
    }

    private void AdmitEncounterText()
    {
        if (_activeEncounterText is not null || _walk.EncounterText is not { } line ||
            !_encounterVisuals.TryGetValue(_walk.Room.Address, out var art))
            return;
        _activeEncounterText = art.Text[line];
        _activeEncounterText.Open();
        GD.Print($"LOGICAL_ROOM_ENCOUNTER_TEXT_OPEN {_walk.Room.Address} text={line:x4}");
    }
}
