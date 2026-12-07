namespace Oracles;

// Independently traced include/wram.s fields used by both item fixtures.
// The harness accepts Ages addresses. The emulated CPU uses native addresses.
internal static class ItemRomFixtureAddress
{
    internal static int ForSeasons(int agesAddress) => agesAddress switch
    {
        0xc688 => 0xc680, 0xc689 => 0xc681, // Equipped B/A.
        0xc6cb => 0xc6c5, // Active ring.
        0xcc08 => 0xcc07, 0xcc09 => 0xcc08, // Graphics slots.
        0xcc29 => 0xcc45, 0xcc2a => 0xcc46, 0xcc2b => 0xcc47, // Input and angle.
        0xcc2c => 0xcc48, 0xcc2d => 0xcc49, 0xcc2e => 0xcc4a, 0xcc30 => 0xcc4c, // Link and room.
        0xcc33 => 0xcc4f, 0xcc34 => 0xcc50, // Collision set and tileset flags.
        0xcc5a => 0xcc75, 0xcc61 => 0xcc7c, // Grab state and immobilization.
        0xcc86 => 0xcca0, 0xcc87 => 0xcca1, // Room edges.
        _ => agesAddress
    };
}
