
namespace Oracles;

// a native D1 actor can use the NPC presenter without becoming an INTERACTION.
internal abstract class ScriptedCompanionRoomEntity(
    NpcCharacter npc, int id, OracleRuntimeState memory, Func<OracleRoomData> currentRoom,
    string animationAssetRoot, string[] animations, int[][] animationSourceOffsets, bool publishOnSetAnimation = true)
    : RoomEntityAdapter<NpcCharacter>(npc, npc.SetTransitionDrawOffset, NativeObjectPool.None),
        INativeSpecialObjectRoomEntity, IFixedRoomEntity, IRoomInitializedCompanion,
        IRoomEntityLifetime, ITalkTarget, IScreenTransitionPreloadRoomEntity
{
    private readonly Vector2 _birthPosition = npc.Position;
    internal NpcCharacter Npc => Entity;
    protected OracleRuntimeState Memory => memory;
    protected OracleRoomData Room => currentRoom();
    public int NativeSpecialObjectId => id;
    public Vector2 NativeSpecialObjectPosition
    {
        get
        {
            if(!CompanionRuntimeState.IsActive(memory,id))return _birthPosition;
            Vector2 position=CompanionRuntimeState.Read(memory).Position;
            // a retained native byte position keeps its existing offscreen world projection.
            if(_birthPosition.X<0 && position.X>=248)position.X-=256;
            if(_birthPosition.Y<0 && position.Y>=248)position.Y-=256;
            return position;
        }
        set => Entity.Position = OracleObjectMath.ToPixelPosition(value);
    }
    public CompanionRoomInitialization? RoomInitialization { get; set; }
    public bool Finished { get; internal set; }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Npc.Position = OracleObjectMath.ToPixelPosition(NativeSpecialObjectPosition);
        var initialization = RoomInitialization is { Pending: true } pending ? pending : null;
        if (initialization is null || AdvanceInitialization(initialization))
            UpdateNativeFrame(frame, initialization is not null);
        if (!Entity.IsRetired) CompleteNativeUpdate();
    }
    private bool AdvanceInitialization(CompanionRoomInitialization initialization)
    {
        Vector2 position = NativeSpecialObjectPosition;
        if (!initialization.Advance(ref position)) return false;
        NativeSpecialObjectPosition = position;
        Finished = initialization.Rejected;
        return !Finished;
    }
    protected abstract void UpdateNativeFrame(RoomEntityFrame frame, bool initializing);

    protected void ApplyAnimationPresentation(int animation)
    {
        if ((uint)animation >= animations.Length)
            throw new NotSupportedException($"{memory.Game} SPECIALOBJECT ${id:x2}: animation ${animation:x2} has no imported stream.");
        Npc.SetScriptAnimation(animations[animation], animationSourceOffsets[animation]);
    }

    protected void SetAnimation(int animation)
    {
        ApplyAnimationPresentation(animation);
        Memory.SetWramByte(0xd130, (byte)animation);
        if (publishOnSetAnimation) PublishAnimation();
    }

    protected void SetVisible(byte visible)
    {
        Memory.SetWramByte(0xd11a, visible);
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(visible), withTerrainEffects: (visible & 0x40) != 0);
    }

    protected void PublishAnimation() =>
        CompanionNativeAnimationDatabase.For(animationAssetRoot).PublishAnimation(Memory, id,
            Memory.ReadWramByte(0xd130), Npc.CurrentAnimationFrame, Npc.CurrentAnimationCounter, Npc.CurrentAnimationParameter);

    // mooshUpdateAsNpc (common special-object handler): both games use
    // the same waiting animation, Link blocking and native priority bucket.
    protected void UpdateWaitingNpc(Player player, int radiusX, int radiusY)
    {
        int animation = Memory.ReadWramByte(0xd13f);
        if (Memory.ReadWramByte(0xd130) != animation) SetAnimation(animation);
        LinkObjectBlocking.PreventPassing(player, Npc.Position, radiusX, radiusY);
        Npc.AdvanceAnimationUpdates(1);
        int priority = ObjectDrawPriority.CompanionRelativeToLink(Npc.Position.Y, player,
            unchecked((sbyte)Memory.ReadWramByte(0xd10f)));
        SetVisible((byte)(0xc0 | ObjectDrawPriority.ToVisibleBucket(priority)));
    }

    protected bool TryForceMountWaitingNpc(Player player, Action<byte> writeMenu,
        Action<ScriptedCompanionRoomEntity, Player, bool> transfer)
    {
        Memory.SetWramByte(0xd13d, 0);
        Npc.SetScriptButtonSensitive(false);
        SetAnimation(1 + Memory.ReadWramByte(0xd108) + Memory.ReadWramByte(0xd138));
        if (!TryForceCompanionMount(player, writeMenu)) return false;
        PublishAnimation();
        transfer(this, player, true);
        return true;
    }

    protected bool TryForceCompanionMount(Player player,Action<byte> writeMenu)
    {
        byte menu=Memory.ReadField("wMenuDisabled");writeMenu(0);
        player.ResetEnemyInvincibility();Memory.SetWramByte(0xd02b,0);
        bool allowed=!CompanionRuntimeState.MountingDisabled(Memory) && player.CanMountCompanion;
        writeMenu(menu);
        if(!allowed)return false;
        CompanionRuntimeState.BeginAnimalMount(Memory);
        return true;
    }
    internal void CompleteNativeUpdate()
    {
        if (!CompanionRuntimeState.IsActive(memory, id)) return;
        if (id == SpecialObjectId.Dimitri) memory.SetField("wDimitriHitNpc", 0);
        CompanionNativeTerrain.Update(memory, Room);
        Entity.SetTerrainEffectsEnabled((memory.ReadWramByte(0xd11a) & 0x40) != 0);
        Entity.SetScriptDrawOffset(new Vector2(0, unchecked((sbyte)memory.ReadWramByte(0xd10f))));
    }
    public NpcCharacter? FindTalkTarget(Player player) =>
        (CompanionRuntimeState.ReadScriptButton(memory) & 1) == 0 && ContainsAButtonPoint(player) ? Entity : null;
    private bool ContainsAButtonPoint(Player player) => Entity.CanScriptTalkTo(player,
        memory.ReadWramByte(0xd126), memory.ReadWramByte(0xd127), 10);
    internal bool TryInteract(Player player)
    {
        if (!CompanionRuntimeState.IsActive(memory, id) || !Entity.ScriptButtonSensitive ||
            CompanionRuntimeState.ReadScriptButton(memory) != 0 || !ContainsAButtonPoint(player)) return false;
        CompanionRuntimeState.WriteScriptButton(memory, 1);
        return true;
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
}
