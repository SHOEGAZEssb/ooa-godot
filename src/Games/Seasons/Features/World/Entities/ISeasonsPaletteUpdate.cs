namespace Oracles;

// palette threads advance before the native object slot pass.
internal interface ISeasonsPaletteUpdate : IRoomEntity
{
    void AdvancePaletteBeforeObjects();
}
