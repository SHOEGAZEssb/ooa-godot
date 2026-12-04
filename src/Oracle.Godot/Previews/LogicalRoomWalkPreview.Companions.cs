using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D[] _unmountedCompanion = [], _companionAirPoses = [];
    private byte[] _mountAir = [], _dismountAir = [];
    private Texture2D[] _ridingCompanion = [];
    private (int LoopStart, byte[] Frames)[] _companionAnimations = [];

    internal void EnableCompanionFixture(CompanionPresets presets, RoomObjectCatalog objects, byte mode,
        ActorMotion motion, ObjectWaterHazards hazards, Stream source, MountedWarpCatalog? mountedWarps, CompanionRegionTilesets? companionTilesets)
    {
        using var pack = new BinaryReader(source);
        if (!pack.ReadBytes(5).AsSpan().SequenceEqual("ORCM\x02"u8) || pack.ReadByte() != (byte)_game)
            throw new InvalidDataException("Invalid Dimitri artwork header.");
        var count = pack.ReadByte();
        _companionAnimations = new (int, byte[])[8];
        for (var index = 0; index < _companionAnimations.Length; index++)
        {
            var length = pack.ReadByte();
            var loop = pack.ReadByte();
            var frames = pack.ReadBytes(length);
            if (loop >= length || frames.Length != length || frames.Any(frame => frame >= count))
                throw new InvalidDataException("Invalid native companion animation.");
            _companionAnimations[index] = (loop, frames);
        }
        _mountAir = ReadAirSequence();
        _dismountAir = ReadAirSequence();
        _unmountedCompanion = Enumerable.Range(0, 4).Select(_ => ReadPose()).ToArray();
        _companionAirPoses = Enumerable.Range(0, 12).Select(_ => ReadPose()).ToArray();
        _ridingCompanion = Enumerable.Range(0, count).Select(_ => ReadPose()).ToArray();
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the companion artwork.");

        _walk.EnableCompanion(motion, hazards, room =>
        {
            // This preview starts after the rescue, before his visiting spawn becomes unavailable.
            var subtype = _game == Game.Ages ? 3 : 4;
            var at = presets.Find(objects.Select(room.Address.Group, room.Address.Index, mode), 12, value => value == subtype);
            return at is { } position && _admit(room.Address) is { } visual ? (position, visual.Layout, visual.CollisionIndex) : null;
        });
        if (mountedWarps is not null)
        {
            _walk.EnableMountedWarps(mountedWarps, room => _admit(room.Address) is { } visual
                ? (new(visual.Layout, visual.CollisionIndex), objects.Select(room.Address.Group, room.Address.Index, companionTilesets?.ObjectMode(room.Address, 12) ?? mode)) : null);
            _walk.StartMountedCompanionFixture();
        }
        else if (_walk.Companion is null)
            throw new ArgumentException("Choose a room with an original rescued Dimitri placement.");

        byte[] ReadAirSequence()
        {
            var length = pack.ReadByte();
            var frames = pack.ReadBytes(length);
            if (frames.Length != length || frames.Any(frame => frame > 2 && frame != 0xff))
                throw new InvalidDataException("Invalid companion air animation.");
            return frames;
        }

        Texture2D ReadPose()
        {
            const int size = 40;
            var pixels = new byte[size * size * 4];
            source.ReadExactly(pixels);
            return Texture(pixels, size);
        }
    }

    private bool DrawCompanion(Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_walk.Companion is not { } companion || _unmountedCompanion.Length == 0)
            return false;
        var riding = companion.Phase == CompanionRidePhase.Riding;
        var art = _unmountedCompanion[companion.Direction];
        if (riding)
        {
            var (loop, frames) = _companionAnimations[companion.Direction + (companion.InWater ? 4 : 0)];
            var age = companion.AnimationAge;
            var frame = age < frames.Length ? age : loop + (age - loop) % (frames.Length - loop);
            art = _ridingCompanion[frames[frame]];
        }
        var pixel = new Vector2(companion.Position.X >> 8, companion.Position.Y >> 8);
        draw(art, origin + pixel - art.GetSize() / 2);
        return riding;
    }

    private Texture2D? CompanionAirPose()
    {
        if (_walk.Companion is not { } companion)
            return null;
        var sequence = companion.Phase switch
        {
            CompanionRidePhase.Mounting => _mountAir,
            CompanionRidePhase.Dismounting => _dismountAir,
            _ => [],
        };
        return companion.AirAge < sequence.Length && sequence[companion.AirAge] != 0xff
            ? _companionAirPoses[sequence[companion.AirAge] * 4 + _walk.Facing] : null;
    }

    private void ObserveCompanion(CompanionRidePhase? phase, bool wasInWater)
    {
        if (_walk.Companion is not { } companion || phase == companion.Phase && wasInWater == companion.InWater)
            return;
        GD.Print($"LOGICAL_ROOM_COMPANION {_game} {_walk.Room.Address} phase={companion.Phase} water={companion.InWater} frame={_walk.Frame}");
    }
}
