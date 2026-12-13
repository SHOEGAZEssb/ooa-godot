namespace Oracles;

/// <summary>Retains OAM part order and palette selection for one imported animation step.</summary>
public readonly record struct ObjectSpriteFrame(int Duration, int SourceOffset, int BasePalette, ObjectSpritePart[] Parts);

/// <summary>Y and X are offsets from the sprite origin in native OAM order.</summary>
public readonly record struct ObjectSpritePart(int Y, int X, int Tile, int Flags);
