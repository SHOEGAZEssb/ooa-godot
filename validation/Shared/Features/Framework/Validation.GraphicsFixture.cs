namespace Oracles;

public sealed partial class ValidationRoot
{
    // Bounded Link/interaction ROM fixtures do not run the destination's
    // enemy and PART graphics loaders. Compare their movement/palette rules
    // from an explicit warm cache in both engines. Cold admission and its
    // VBlank continuation are tested independently through actual ROM routes.
    private static void StageResidentGraphicsForBoundedReference(RoomEntityManager entities,
        Func<int, byte> readReference, Action<int, byte> writeReference, string context)
    {
        // cutscene03 has already executed the original room loader. Enumerate
        // physical allocations in that reference (not clone actor admission)
        // and resolve the pinned imported graphics descriptors.
        string root = entities.AssetRoot;
        var headers = new List<byte>();
        for (int page = 0xd0; page <= 0xdf; page++)
        {
            int address = page << 8;
            if (readReference(address + 0x80) != 0)
                headers.Add(EnemyDefinitionDatabase.For(root).GraphicsHeader(readReference(address + 0x81)));
            if (readReference(address + 0xc0) != 0)
                headers.Add(PartGraphicsHeaders.For(root).Get(readReference(address + 0xc1)));
            if (page >= 0xd2 && readReference(address + 0x40) != 0)
                headers.Add(InteractionGraphicsHeaders.For(root).Get(readReference(address + 0x41),
                    readReference(address + 0x42)));
        }
        byte[] resident = headers.Where(header => header != 0).Distinct().ToArray();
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
