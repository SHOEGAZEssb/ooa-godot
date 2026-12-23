namespace Oracles;

internal sealed class MoblinCannonData
{
    internal string AssetRoot { get; }
    internal Vector2 Radius { get; }
    internal Vector2 BombRadius { get; }
    internal int DamageQuarters { get; }
    internal InteractionExplosionVisual Explosion { get; }
    private readonly EnemyProjectileVisualRecord _cannon, _bomb;
    private readonly byte[] _offsets;

    internal MoblinCannonData(string root)
    {
        AssetRoot = root;
        var rows = GeneratedTable.Load(root + "effects/moblin_cannon.tsv",
            new("Seasons PART $2d/$3f and INTERAC $56", GeneratedTableKeySemantics.Unique,
                ["actor", "sprite", "tile-base", "palette", "inverted", "radius-y", "radius-x",
                 "damage-quarters", "animations-base64", "source"], ["actor"], headerRequired: true)).Rows;
        if (rows.Count != 3) throw new InvalidOperationException("Seasons PART $2d: incomplete cannon graphics.");
        _cannon = ReadActor(rows[0], "part2d", 4);
        Radius = new(rows[0].UnsignedDecimal(6), rows[0].UnsignedDecimal(5));
        _bomb = ReadActor(rows[1], "part3f", 2);
        BombRadius = new(rows[1].UnsignedDecimal(6), rows[1].UnsignedDecimal(5));
        DamageQuarters = rows[1].UnsignedDecimal(7);
        var explosion = ReadActor(rows[2], "interaction56", 1);
        Explosion = new(root, explosion.Sprites[0], explosion.TileBase, explosion.Palette, explosion.Animations[0]);
        _offsets = OracleGraphicsData.ReadBytes(root + "effects/moblin_cannon_offsets.bin", 8);

        EnemyProjectileVisualRecord ReadActor(GeneratedTableRow row, string actor, int count)
        {
            if (row.RequiredString(0) != actor) throw row.Invalid(0, actor);
            var animations = row.EncodedAnimations(8);
            if (animations.Length != count) throw row.Invalid(8, $"{count} {actor} animations");
            return new(root, [row.RequiredString(1)], row.UnsignedDecimal(2), row.UnsignedDecimal(3),
                row.Boolean01(4), animations);
        }
    }

    internal Vector2 ExplosionOffset(int index) =>
        new((sbyte)_offsets[index * 2 + 1], (sbyte)_offsets[index * 2]);

    internal EnemyAnimationPlayer Cannon(Node2D actor, int subId) => Load(actor, _cannon, subId);
    internal EnemyAnimationPlayer Bomb(Node2D actor) => Load(actor, _bomb, 0);
    // kingMoblinBomb_explode switches to the common sprite bank, retaining PART $3f animation 1.
    internal EnemyAnimationPlayer Blast(Node2D actor) => Load(actor, _bomb with {
        Sprites = [Explosion.Sprite], TileBase = Explosion.TileBase, Palette = Explosion.Palette,
        SourceGrayscaleInverted = true }, 1);

    private static EnemyAnimationPlayer Load(Node2D actor, EnemyProjectileVisualRecord visual, int index)
    {
        var player = new EnemyAnimationPlayer(actor, 1);
        player.Load(EnemyVisualSource.LoadComposite(visual.Sprites, visual.AssetRoot), [visual.Animations[index]],
            visual.TileBase, visual.Palette, sourceGrayscaleInverted: visual.SourceGrayscaleInverted, positionedOam: true);
        player.SetAnimation(0);
        return player;
    }
}
