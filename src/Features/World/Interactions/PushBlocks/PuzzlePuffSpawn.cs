
namespace Oracles;

// INTERAC05 uses the physical interaction walk; a newly allocated lower
// page cannot run until the next pass, even if its producer ran this update.
internal sealed record PuzzlePuffSpawn(
    Vector2 Position,
    int Sound,
    bool Flickers = false,
    int ZHigh = 0,
    bool AlwaysUpdates = true)
    : RoomEntitySpawn(UpdateThisFrame: false);
