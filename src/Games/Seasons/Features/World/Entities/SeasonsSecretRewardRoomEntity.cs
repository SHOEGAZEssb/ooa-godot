namespace Oracles;

internal abstract class SeasonsSecretRewardRoomEntity : NativeNpcRoomEntity, ISeasonsPaletteUpdate
{
    protected readonly SeasonsGameplaySession _session;
    protected readonly SeasonsTalkNpcDatabase _data;
    private readonly NativeObjectInstruction _source;
    private bool _fading;

    protected SeasonsSecretRewardRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    { _session = session; _data = data; _source = source; }

    internal void CreateSparkle(Vector2 position) => _session.Entities.TryAllocateInteraction(() =>
        new SeasonsTempleSparkleRoomEntity(_session, _data, _source with
        {
            Id = InteractionId.Sparkle, SubId = 0, X = (int)position.X, Y = (int)position.Y
        }, _session.Room));

    internal void Fade(bool fadeOut, int delay = 1)
    {
        _session.Transitions.BeginNativeWhiteFade(fadeOut, delay);
        _fading = true;
    }

    void ISeasonsPaletteUpdate.AdvancePaletteBeforeObjects()
    {
        if (!_fading) return;
        if (_session.Transitions.NativePaletteFadeActive) _session.Transitions.AdvanceNativeWhiteFade();
        else _fading = false;
    }

    public override void ReleaseNativeInteractionSlot()
    {
        if (_fading) _session.Transitions.CancelNativeWhiteFade(clearPresentation: true);
        base.ReleaseNativeInteractionSlot();
    }
}
