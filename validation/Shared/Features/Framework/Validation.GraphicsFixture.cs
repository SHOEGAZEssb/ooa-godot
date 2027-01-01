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

    private static bool GroundTreasureHasPixels(GroundTreasurePickup pickup)
    {
        if (pickup.CurrentTexture is not { } texture) return false;
        using Image image = texture.GetImage();
        return image.GetUsedRect().HasArea();
    }

    // bypass the cache, but compose with the same production frame descriptor.
    private static Texture2D BuildUncachedOamTexture(Image source, string encodedOam, int tileBase,
        int basePalette, Color[]? paletteOverride = null, bool sourceGrayscaleInverted = true,
        int sourceOffset = 0) => OracleOamCompositor.ComposeUncached(
            new OamFrameSource(source, encodedOam, tileBase, sourceGrayscaleInverted, sourceOffset,
                CompositionMode.Fixed32), basePalette, paletteOverride, null).Texture;

    private static (Texture2D Texture, Vector2 Offset) BuildUncachedPositionedOamTexture(
        Image source, string encodedOam, int tileBase, int basePalette, Color[]? paletteOverride,
        bool sourceGrayscaleInverted, int sourceOffset = 0)
    {
        var frame = OracleOamCompositor.ComposeUncached(
            new OamFrameSource(source, encodedOam, tileBase, sourceGrayscaleInverted, sourceOffset,
                CompositionMode.Positioned), basePalette, paletteOverride, null);
        return (frame.Texture, frame.Offset);
    }

    private static (Texture2D Texture, Vector2 Offset) BuildUncachedPositionedOamTextureWithPalettes(
        Image source, string encodedOam, int tileBase, int basePalette,
        IReadOnlyDictionary<int, Color[]> paletteOverrides, bool sourceGrayscaleInverted,
        int sourceOffset = 0)
    {
        var frame = OracleOamCompositor.ComposeUncached(
            new OamFrameSource(source, encodedOam, tileBase, sourceGrayscaleInverted, sourceOffset,
                CompositionMode.Positioned), basePalette, null, paletteOverrides);
        return (frame.Texture, frame.Offset);
    }

    private static Image LoadRawValidationPng(string path)
    {
        Image image = new();
        Error error = image.LoadPngFromBuffer(FileAccess.GetFileAsBytes(path));
        if (error != Error.Ok)
        {
            image.Dispose();
            throw new InvalidOperationException($"Could not decode validation PNG {path}: {error}.");
        }
        if (image.GetFormat() != Image.Format.Rgba8)
            image.Convert(Image.Format.Rgba8);
        return image;
    }
}
