
namespace Oracles;

/// <summary>Shares imported graphics and immutable OAM compositions. Treat returned images as read-only.</summary>
internal static class OracleGraphicsCache
{
    private static int _applicationOwners;
    private static readonly HashSet<Action> ApplicationCacheReleases = new();

    // static feature caches register once and participate in every root lifetime.
    internal static void RegisterApplicationCache(Action clear) => ApplicationCacheReleases.Add(clear);

    internal static void ApplicationEnteredTree() => _applicationOwners++;

    internal static void ApplicationExitedTree()
    {
        if (_applicationOwners == 0)
            throw new InvalidOperationException("A graphics cache owner exited without entering the tree.");
        if (--_applicationOwners == 0) Shutdown();
    }

    private static readonly Dictionary<string, Image> SourceImages =
        new(StringComparer.Ordinal);
    private static readonly Dictionary<string, Texture2D> MonochromeFonts =
        new(StringComparer.Ordinal);
    // Keep the exact RGBA8 upload for software composition. Only the immutable
    // imported fonts qualify. Mutable textures still require a fresh readback.
    private static readonly Dictionary<Texture2D, (byte[] Pixels, int Width)> FontPixels = new();
    private static readonly Dictionary<CompositeKey, Image> CompositeImages = new();
    private static readonly Dictionary<ulong, ulong> ImageHashes = new();
    private static readonly HashSet<ulong> ImmutableImages = new();
    private static readonly Dictionary<ulong, OracleImagePixels> ImagePixels = new();
    private static readonly Dictionary<string, AnimationDefinition> AnimationDefinitions =
        new(StringComparer.Ordinal);
    private static readonly Dictionary<OamKey, OamFrame> OamFrames = new();
    private static readonly Dictionary<OamCellKey, Texture2D> OamCells = new();
    private static IOracleGraphicsCacheObserver? _observer;


    internal static void SetObserver(IOracleGraphicsCacheObserver? observer) =>
        _observer = observer;

    internal static Texture2D[] BuildAnimationTextures(
        Image source,
        AnimationFrameDefinition[] frames,
        int tileBase,
        int palette)
    {
        var result = new Texture2D[frames.Length];
        for (int index = 0; index < frames.Length; index++)
        {
            result[index] = OracleOamCompositor.BuildOamTexture(
                source, frames[index].EncodedOam, tileBase, palette);
        }
        return result;
    }

    internal static Image LoadImage(string path)
    {
        if (SourceImages.TryGetValue(path, out Image? cached))
        {
            Observe(OracleGraphicsCacheOperation.SourceHit, path);
            return cached;
        }

        // imported .png.bin streams bypass texture creation and GPU readback.
        // Never fall back to a remapped GPU resource when packaging is incomplete.
        byte[] encoded = OracleAssetCache.ReadBytes(path + ".bin");
        Image image = new();
        Error error = image.LoadPngFromBuffer(encoded);
        if (error != Error.Ok)
        {
            image.Dispose();
            throw new InvalidOperationException($"CPU graphics {path}.bin failed PNG decoding: {error}.");
        }
        if (image.IsEmpty())
        {
            image.Dispose();
            throw new InvalidOperationException($"Graphics resource {path} produced an empty image.");
        }
        if (image.GetFormat() != Image.Format.Rgba8)
            image.Convert(Image.Format.Rgba8);

        SourceImages.Add(path, image);
        ImmutableImages.Add(image.GetInstanceId());
        ImageHashes.Add(image.GetInstanceId(), PixelHash(image));
        Observe(OracleGraphicsCacheOperation.SourceLoad, path);
        return image;
    }

    internal static Texture2D LoadMonochromeFont(string path)
    {
        if (MonochromeFonts.TryGetValue(path, out Texture2D? cached))
            return cached;

        Image source = LoadImage(path);
        Texture2D texture = OracleTileRenderer.BuildMonochromeFontTexture(source, out byte[] pixels);
        FontPixels.Add(texture, (pixels, source.GetWidth()));
        MonochromeFonts.Add(path, texture);
        return texture;
    }

    internal static bool TryGetFontPixels(Texture2D texture, out (byte[] Pixels, int Width) pixels) =>
        FontPixels.TryGetValue(texture, out pixels);

    internal static (byte[] Pixels, int Stride) LoadFontPixels(string path)
    {
        var font = FontPixels[LoadMonochromeFont(path)];
        return (font.Pixels, font.Width * 4);
    }

    /// <summary>Pairs consecutive 2bpp tiles into 8x16 OBJ cells.</summary>
    internal static Image LoadTwoBitSpriteSheet(
        string path,
        int expectedByteLength,
        int cellsPerRow = 16)
    {
        if (expectedByteLength <= 0 || (expectedByteLength & 0x1f) != 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(expectedByteLength),
                "A 2bpp 8x16 sprite stream must contain complete 32-byte cells.");
        }
        if (cellsPerRow <= 0)
            throw new ArgumentOutOfRangeException(nameof(cellsPerRow));

        string cacheKey = $"2bpp:{expectedByteLength}:{cellsPerRow}:{path}";
        if (SourceImages.TryGetValue(cacheKey, out Image? cached))
        {
            Observe(OracleGraphicsCacheOperation.SourceHit, path);
            return cached;
        }

        byte[] bytes = OracleAssetCache.ReadBytes(path);
        if (bytes.Length != expectedByteLength)
        {
            throw new InvalidOperationException(
                $"{path} should contain {expectedByteLength} bytes, got {bytes.Length}.");
        }

        Image image = DecodeTwoBitSpriteSheet(bytes, cellsPerRow);
        SourceImages.Add(cacheKey, image);
        ImmutableImages.Add(image.GetInstanceId());
        ImageHashes.Add(image.GetInstanceId(), PixelHash(image));
        Observe(OracleGraphicsCacheOperation.SourceLoad, path);
        return image;
    }

    // mutable native graphics owners decode their own snapshots through the
    // same rasterizer; only immutable asset loads enter SourceImages.
    internal static Image DecodeTwoBitSpriteSheet(ReadOnlySpan<byte> bytes,int cellsPerRow=16,bool spriteEncoding=true)
    {
        if(bytes.Length==0||(bytes.Length&31)!=0||cellsPerRow<=0)
            throw new ArgumentException("A 2bpp sprite snapshot requires complete 32-byte cells and a positive row width.");
        int cellCount = bytes.Length / 32;
        int cellRows = (cellCount + cellsPerRow - 1) / cellsPerRow;
        int width = cellsPerRow * 8;
        int height = cellRows * 16;
        // decode in managed memory and upload once, avoiding a native call for
        // every pixel. Unused cells in the final row remain opaque black.
        byte[] pixels = new byte[width * height * 4];
        for (int offset = 3; offset < pixels.Length; offset += 4)
            pixels[offset] = 255;
        for (int cell = 0; cell < cellCount; cell++)
        for (int tileY = 0; tileY < 2; tileY++)
        for (int y = 0; y < 8; y++)
        {
            int byteOffset = cell * 32 + tileY * 16 + y * 2;
            byte low = bytes[byteOffset];
            byte high = bytes[byteOffset + 1];
            for (int x = 0; x < 8; x++)
            {
                int bit = 7 - x;
                int shade = ((low >> bit) & 1) | (((high >> bit) & 1) << 1);
                byte value = (byte)((spriteEncoding?shade:3-shade) * 85);
                int pixelOffset = ((cell / cellsPerRow * 16 + tileY * 8 + y) * width +
                    cell % cellsPerRow * 8 + x) * 4;
                pixels[pixelOffset] = value;
                pixels[pixelOffset + 1] = value;
                pixels[pixelOffset + 2] = value;
            }
        }

        return Image.CreateFromData(width, height, false, Image.Format.Rgba8, pixels);
    }

    internal static Image AppendGraphics(Image source, string extraPath, bool invertExtra = false)
    {
        Image extra = LoadImage(extraPath);
        int extraOffset = Mathf.CeilToInt(source.GetWidth() / 128.0f) * 128;
        CompositeKey key = new CompositeKey(
            source.GetInstanceId(), extra.GetInstanceId(), extraOffset, invertExtra);
        if (CompositeImages.TryGetValue(key, out Image? cached))
        {
            if (_observer is not null)
            {
                Observe(
                    OracleGraphicsCacheOperation.CompositeHit,
                    $"{source.GetInstanceId():x16}+{extraPath}");
            }
            return cached;
        }

        Image combined = Image.CreateEmpty(
            extraOffset + extra.GetWidth(),
            Math.Max(source.GetHeight(), extra.GetHeight()),
            false,
            Image.Format.Rgba8);
        combined.BlitRect(
            source,
            new Rect2I(0, 0, source.GetWidth(), source.GetHeight()),
            Vector2I.Zero);
        combined.BlitRect(
            extra,
            new Rect2I(0, 0, extra.GetWidth(), extra.GetHeight()),
            new Vector2I(extraOffset, 0));
        if (invertExtra)
        {
            byte[] pixels = combined.GetData();
            for (int y = 0; y < extra.GetHeight(); y++)
            for (int x = extraOffset; x < combined.GetWidth(); x++)
            for (int channel = 0; channel < 3; channel++)
            {
                int index = (y * combined.GetWidth() + x) * 4 + channel;
                pixels[index] = (byte)(255 - pixels[index]);
            }
            combined.SetData(combined.GetWidth(), combined.GetHeight(), false, Image.Format.Rgba8, pixels);
        }

        CompositeImages.Add(key, combined);
        ImmutableImages.Add(combined.GetInstanceId());
        ImageHashes.Add(combined.GetInstanceId(), PixelHash(combined));
        if (_observer is not null)
        {
            Observe(
                OracleGraphicsCacheOperation.CompositeBuild,
                $"{source.GetInstanceId():x16}+{extraPath}");
        }
        return combined;
    }

    internal static OamFrame GetOrCreateOamFrame(
        Image source,
        string encodedOam,
        int tileBase,
        int basePalette,
        int sourceOffset,
        Color[]? paletteOverride,
        IReadOnlyDictionary<int, Color[]>? paletteOverrides,
        bool sourceGrayscaleInverted,
        CompositionMode composition,
        Func<OamFrame> factory)
    {
        int loopMarker = encodedOam.LastIndexOf('~');
        if (loopMarker >= 0)
            encodedOam = encodedOam[..loopMarker];

        (ulong colors01, ulong colors23) = PackPalette(paletteOverride);
        ulong sourceId = source.GetInstanceId();
        if (!ImageHashes.TryGetValue(sourceId, out ulong sourceHash))
        {
            sourceHash = PixelHash(source);
            ImageHashes.Add(sourceId, sourceHash);
        }
        OamKey key = new OamKey(
            sourceId,
            sourceHash,
            encodedOam,
            tileBase,
            basePalette,
            sourceOffset,
            paletteOverride is not null,
            colors01,
            colors23,
            PaletteOverridesKey(paletteOverrides),
            sourceGrayscaleInverted,
            composition);
        if (OamFrames.TryGetValue(key, out OamFrame cached))
        {
            if (_observer is not null)
            {
                Observe(
                    OracleGraphicsCacheOperation.OamFrameHit,
                    $"{sourceId:x16}:{tileBase:x2}:{basePalette:x2}:" +
                    $"{sourceOffset:x}:{composition}:{encodedOam}");
            }
            return cached;
        }

        OamFrame created = factory();
        OamFrames.Add(key, created);
        if (_observer is not null)
        {
            Observe(
                OracleGraphicsCacheOperation.OamFrameBuild,
                $"{sourceId:x16}:{tileBase:x2}:{basePalette:x2}:" +
                $"{sourceOffset:x}:{composition}:{encodedOam}");
        }
        return created;
    }

    internal static Texture2D GetOrCreateOamCell(
        Image source,
        int tile,
        byte flags,
        Color[] palette,
        bool sourceGrayscaleInverted,
        Func<Texture2D> factory)
    {
        ulong sourceId = source.GetInstanceId();
        if (!ImageHashes.TryGetValue(sourceId, out ulong sourceHash))
        {
            sourceHash = PixelHash(source);
            ImageHashes.Add(sourceId, sourceHash);
        }
        (ulong colors01, ulong colors23) = PackPalette(palette);
        var key = new OamCellKey(
            sourceId, sourceHash, tile, flags, colors01, colors23,
            sourceGrayscaleInverted);
        if (OamCells.TryGetValue(key, out Texture2D? cached))
        {
            if (_observer is not null)
            {
                Observe(
                    OracleGraphicsCacheOperation.OamCellHit,
                    $"{sourceId:x16}:{tile:x2}:{flags:x2}:" +
                    $"{sourceGrayscaleInverted}");
            }
            return cached;
        }
        Texture2D created = factory();
        OamCells.Add(key, created);
        if (_observer is not null)
        {
            Observe(
                OracleGraphicsCacheOperation.OamCellBuild,
                $"{sourceId:x16}:{tile:x2}:{flags:x2}:" +
                $"{sourceGrayscaleInverted}");
        }
        return created;
    }

    internal static AnimationDefinition GetAnimationDefinition(string encodedAnimation)
    {
        if (AnimationDefinitions.TryGetValue(
            encodedAnimation, out AnimationDefinition? cached))
        {
            Observe(
                OracleGraphicsCacheOperation.AnimationHit,
                encodedAnimation);
            return cached;
        }

        string framesSource = encodedAnimation;
        int loopStart = 0;
        int loopMarker = framesSource.LastIndexOf('~');
        if (loopMarker >= 0 && loopMarker < framesSource.Length - 1 &&
            int.TryParse(framesSource[(loopMarker + 1)..], out int parsedLoopStart))
        {
            loopStart = Math.Max(0, parsedLoopStart);
            framesSource = framesSource[..loopMarker];
        }

        var frames = new List<AnimationFrameDefinition>();
        foreach (string encodedFrame in framesSource.Split(
            '|', StringSplitOptions.RemoveEmptyEntries))
        {
            int separator = encodedFrame.IndexOf('@');
            if (separator < 0)
                continue;
            string metadata = encodedFrame[..separator];
            int comma = metadata.IndexOf(',');
            string durationSource = comma < 0 ? metadata : metadata[..comma];
            string parameterSource = comma < 0 ? string.Empty : metadata[(comma + 1)..];
            if (!int.TryParse(durationSource, out int duration) ||
                (parameterSource.Length > 0 &&
                    !int.TryParse(parameterSource, out _)))
            {
                continue;
            }
            int parameter = parameterSource.Length == 0
                ? 0
                : int.Parse(parameterSource);
            frames.Add(new AnimationFrameDefinition(
                Math.Max(1, duration), parameter, encodedFrame[(separator + 1)..]));
        }

        AnimationDefinition definition = new AnimationDefinition(frames.ToArray(), loopStart);
        AnimationDefinitions.Add(encodedAnimation, definition);
        Observe(
            OracleGraphicsCacheOperation.AnimationBuild,
            encodedAnimation);
        return definition;
    }

    internal static Image LoadRawPngForValidation(string path)
    {
        Image image = new();
        Error error = image.LoadPngFromBuffer(FileAccess.GetFileAsBytes(path));
        if (error != Error.Ok)
            throw new InvalidOperationException($"Could not decode validation PNG {path}: {error}.");
        if (image.GetFormat() != Image.Format.Rgba8)
            image.Convert(Image.Format.Rgba8);
        return image;
    }

    internal static ulong PixelHash(Image image)
    {
        ulong hash = 14695981039346656037UL;
        Hash(ref hash, image.GetWidth());
        Hash(ref hash, image.GetHeight());
        Hash(ref hash, (int)image.GetFormat());
        foreach (byte value in image.GetData())
        {
            hash ^= value;
            hash *= 1099511628211UL;
        }
        return hash;
    }

    internal static OracleImagePixels GetImagePixels(Image source)
    {
        ulong id = source.GetInstanceId();
        // only cache images this owner loaded or assembled as immutable art.
        // Live VRAM and caller-owned images receive a fresh composition snapshot.
        if (!ImmutableImages.Contains(id)) return new OracleImagePixels(source);
        if (!ImagePixels.TryGetValue(id, out OracleImagePixels? pixels))
        {
            pixels = new OracleImagePixels(source);
            ImagePixels.Add(id, pixels);
        }
        return pixels;
    }

    private static void Shutdown()
    {
        foreach (Action clear in ApplicationCacheReleases) clear();
        ImagePixels.Clear();
        ImmutableImages.Clear();
        MonochromeFonts.Clear();
        FontPixels.Clear();
        OamCells.Clear();
        OamFrames.Clear();
        AnimationDefinitions.Clear();
        CompositeImages.Clear();
        SourceImages.Clear();
        ImageHashes.Clear();
        _observer = null;
    }

    private static void Observe(
        OracleGraphicsCacheOperation operation,
        string key) =>
        _observer?.OnGraphicsCacheOperation(
            new OracleGraphicsCacheObservation(operation, key));

    private static (ulong Colors01, ulong Colors23) PackPalette(Color[]? palette)
    {
        if (palette is null)
            return (0, 0);
        if (palette.Length != 4)
            throw new ArgumentException(
                "A cached GBC OBJ palette must contain four colors.", nameof(palette));
        ulong colors01 = palette[0].ToRgba32() | (ulong)palette[1].ToRgba32() << 32;
        ulong colors23 = palette[2].ToRgba32() | (ulong)palette[3].ToRgba32() << 32;
        return (colors01, colors23);
    }

    private static string PaletteOverridesKey(
        IReadOnlyDictionary<int, Color[]>? palettes)
    {
        if (palettes is null || palettes.Count == 0)
            return string.Empty;
        var keys = new List<int>(palettes.Keys);
        keys.Sort();
        var parts = new List<string>(keys.Count);
        foreach (int key in keys)
        {
            Color[] palette = palettes[key];
            if (palette.Length != 4)
            {
                throw new ArgumentException(
                    $"Cached GBC OBJ palette {key} must contain four colors.",
                    nameof(palettes));
            }
            parts.Add($"{key}:" + string.Join(',', Array.ConvertAll(
                palette, color => color.ToRgba32().ToString("x8"))));
        }
        return string.Join(';', parts);
    }

    private static void Hash(ref ulong hash, int value)
    {
        for (int shift = 0; shift < 32; shift += 8)
        {
            hash ^= (byte)(value >> shift);
            hash *= 1099511628211UL;
        }
    }
}

internal readonly record struct AnimationFrameDefinition(int Duration, int Parameter, string EncodedOam);

internal enum CompositionMode : byte
{
    Fixed32,
    Positioned
}

internal readonly record struct CompositeKey(ulong BaseImageId, ulong ExtraImageId, int ExtraOffset, bool InvertExtra);

internal readonly record struct OamKey(ulong SourceImageId, ulong SourceHash, string EncodedOam, int TileBase, int BasePalette, int SourceOffset, bool HasPaletteOverride, ulong PaletteColors01, ulong PaletteColors23, string PaletteOverrides, bool SourceGrayscaleInverted, CompositionMode Composition);

internal readonly record struct OamCellKey(
    ulong SourceImageId,
    ulong SourceHash,
    int Tile,
    byte Flags,
    ulong PaletteColors01,
    ulong PaletteColors23,
    bool SourceGrayscaleInverted);

internal sealed record AnimationDefinition(AnimationFrameDefinition[] Frames, int LoopStart);
