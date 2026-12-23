namespace Oracles;

public sealed partial class ValidationRoot
{
    // Bounded Link/interaction ROM fixtures do not run the destination's
    // enemy and PART graphics loaders. Compare their movement/palette rules
    // from an explicit warm cache in both engines. Cold admission and its
    // VBlank continuation are tested independently through actual ROM routes.
    private static void StageResidentGraphicsForBoundedReference(RoomEntityManager entities,
        Action<int, byte> writeReference, string context)
    {
        byte[] resident = entities.EntityAdapters<IRoomEntity>()
            .OfType<INativeObjectGraphicsInitialization>()
            .Select(actor => actor.PendingGraphicsHeader)
            .OfType<byte>().Where(header => header != 0).Distinct().ToArray();
        FailIf(resident.Length > 8, $"{context}: destination warm-cache fixture exceeds native graphics slots.");
        var memory = entities.RuntimeState;
        entities.ObjectGraphics.ClearResidentHeaders();
        int graphics = memory.FieldAddress("wLoadedObjectGfx");
        memory.SetWramByte(graphics - 2, 0);
        writeReference(graphics - 2, 0);
        for (int offset = 0; offset < 16; offset++) writeReference(graphics + offset, 0);
        for (int slot = 0; slot < resident.Length; slot++)
        {
            int address = graphics + slot * 2;
            memory.SetWramByte(address, resident[slot]);
            memory.SetWramByte(address + 1, 1);
            writeReference(address, resident[slot]);
            writeReference(address + 1, 1);
        }
    }
}
