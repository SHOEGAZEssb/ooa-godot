
namespace Oracles;

/// <summary>
/// Shared access to w1Companion motion and remembered-companion fields.
/// Native handlers own the slot's state bytes; room identity comes from the
/// room/entity owners rather than private metadata over the object union.
/// </summary>
internal static class CompanionRuntimeState
{
    private const int Active = 0xd100;
    internal const byte CompanionObjectIndex = Active >> 8;
    private const int Id = 0xd101;
    // include/structs.s: SpecialObject motion; $02-$05 are subid/var03/state/substate.
    private const int Direction = 0xd108;
    private const int Y = 0xd10a;
    private const int X = 0xd10c;
    // include/structs.s: w1Companion contact fields, independent of the current D1 owner.
    internal const int DamageToApply = 0xd125;
    private const int CollisionRadiusY = 0xd126;
    private const int CollisionRadiusX = 0xd127;
    internal static Vector2 ReadCollisionRadii(OracleRuntimeState state) =>
        new(state.ReadWramByte(CollisionRadiusX), state.ReadWramByte(CollisionRadiusY));
    internal const int ContactSignal = 0xd12a;
    internal const int InvincibilityCounter = 0xd12b;
    internal const int KnockbackAngle = 0xd12c;
    internal const int KnockbackCounter = 0xd12d;
    internal const int Var38 = 0xd138;

    // commonCode.s:updateLinkInvincibilityCounter uses palette 5 in OBJ bank 1.
    internal const int DamagePalette = 5;
    private const byte DamageFlags = 0x0d;
    private const int LinkBackupFlags = 0xd01b;
    private const int LinkFlags = 0xd01c;
    private const int CompanionBackupFlags = 0xd11b;
    private const int CompanionFlags = 0xd11c;

    internal static bool DamagePaletteActive(OracleRuntimeState state) =>
        state.ReadWramByte(CompanionFlags) == DamageFlags;

    // companionFlashFromChargingAnimation runs before updateLinkInvincibilityCounter.
    // Any nonzero counter overwrites the charge palette, even when it reaches zero
    // on this update and restores the normal colors.
    internal static bool ShouldFlashCharge(RoomEntityFrame frame)
    {
        const int flashPhaseBit = 0x04;
        return frame.Player.InvincibilityFrames == 0 && (frame.Counter & flashPhaseBit) == 0;
    }

    internal static void CopyRiderPalette(OracleRuntimeState state, bool flashing)
    {
        // func_410d@label_05_010 keeps the animal's own palette unless Link has an override.
        byte flags = flashing ? DamageFlags : state.ReadWramByte(LinkFlags);
        state.SetWramByte(CompanionFlags, flags == state.ReadWramByte(LinkBackupFlags)
            ? state.ReadWramByte(CompanionBackupFlags) : flags);
    }

    // Ages wDisallowMountingCompanion. The interaction owns its countdown.
    internal static bool MountingDisabled(OracleRuntimeState state) => state.ReadField("wDisallowMountingCompanion") != 0;
    internal static void SetMountingLock(OracleRuntimeState state, int frames) => state.SetField("wDisallowMountingCompanion", checked((byte)frames));

    internal static bool IsActive(OracleRuntimeState state, int id) =>
        state.ReadWramByte(Active) != 0 &&
        state.ReadWramByte(Id) == id;

    internal static bool AnyActive(OracleRuntimeState state) =>
        state.ReadWramByte(Active) != 0;

    internal static bool ControlsLink(OracleRuntimeState state) =>
        state.ReadField("wLinkObjectIndex") == CompanionObjectIndex;

    internal static int ReadCutsceneId(OracleRuntimeState state)=>state.ReadWramByte(Id);
    internal static int ReadCutsceneSubid(OracleRuntimeState state)=>state.ReadWramByte(0xd102);
    internal static void BeginCutscene(OracleRuntimeState state,int id,int subid,Vector2 position)
    {
        if(id is <0x0f or >0x12)throw new ArgumentOutOfRangeException(nameof(id));
        state.SetWramByte(Active,1);state.SetWramByte(Id,(byte)id);state.SetWramByte(0xd102,(byte)subid);
        state.SetWramByte(0xd10b,(byte)position.Y);state.SetWramByte(0xd10d,(byte)position.X);
    }
    internal static void ReplaceCutscene(OracleRuntimeState state,int id,int subid,Vector2 position)
    {
        for(int address=Id;address<0xd140;address++)state.SetWramByte(address,0);
        // native replacement retains enabled, rather than allocating again.
        state.SetWramByte(Id,(byte)id);state.SetWramByte(0xd102,(byte)subid);
        state.SetWramByte(0xd10b,(byte)position.Y);state.SetWramByte(0xd10d,(byte)position.X);
    }
    internal static int ReadScriptSignals(OracleRuntimeState state)=>state.ReadWramByte(0xd13e);
    internal static void OrScriptSignals(OracleRuntimeState state,int mask)=>state.SetWramByte(0xd13e,(byte)(ReadScriptSignals(state)|mask));
    internal static int ReadScriptButton(OracleRuntimeState state)=>state.ReadWramByte(0xd13d);
    internal static void WriteScriptButton(OracleRuntimeState state,int value)=>state.SetWramByte(0xd13d,checked((byte)value));
    internal static void ClearScriptScratch(OracleRuntimeState state)
    {state.SetWramByte(0xd13d,0);state.SetWramByte(0xd13e,0);}

    internal static ActiveCompanion Read(OracleRuntimeState state) => new(
        state.ReadWramByte(Id),
        state.ReadWramByte(Direction),
        ReadPositionWord(state, Y),
        ReadPositionWord(state, X));

    internal static void BeginIdle(OracleRuntimeState state, int id, Vector2 position)
    {
        // loadRememberedCompanion/companionSpawner write only the header and highs.
        state.SetWramByte(Active, 1);
        state.SetWramByte(Id, checked((byte)id));
        state.SetWramByte(Y + 1, OracleObjectPosition.HighByte(position.Y));
        state.SetWramByte(X + 1, OracleObjectPosition.HighByte(position.X));
    }

    internal static void Begin(
        OracleRuntimeState state,
        int id,
        Vector2 position,
        int direction)
    {
        // retained cart/raft/carry/mount owners survive setObjectsEnabledTo2.
        state.SetWramByte(Active, 3);
        state.SetWramByte(Id, checked((byte)id));
        Update(state, id, position, direction);
    }

    internal static void BeginAnimalMount(OracleRuntimeState state)
    {
        // companionTryToMount runs before the terrain pass replaces wWarpsDisabled with var3c.
        state.SetField("wDisableWarpTiles", 1);
        state.SetField("wWarpsDisabled", 1);
        state.SpecialObjectSlotState = AnimalCompanionState.Mounting;
    }

    internal static void BeginAnimalRide(
        OracleRuntimeState state,
        OracleSaveData saveData,
        int id,
        Vector2 position,
        int direction)
    {
        RequireSameGame(state, saveData);
        if (id is not (SpecialObjectId.Ricky or SpecialObjectId.Dimitri or SpecialObjectId.Moosh))
            throw new ArgumentOutOfRangeException(nameof(id), id,
                $"SPECIALOBJECT ${id:x2} cannot finalize animal mounting.");
        Begin(state, id, position, direction);
        // commonCode.s:companionFinalizeMounting changes state, not just retention.
        state.SpecialObjectSlotState = AnimalCompanionState.Riding;
        state.SetWramByte(0xd109, 0xff);
        state.SetWramByte(0xd13c, 0xff);
        state.SetWramByte(0xd11a, (byte)((state.ReadWramByte(0xd11a) & 0xc0) | 1));
        state.SetWramByte(0xd13d, 0);
        state.SetField("wDisableScreenTransitions", 0);
        SetLastAnimalMountPosition(saveData, position);
        state.SetField("wLinkObjectIndex", CompanionObjectIndex);
    }

    internal static void Update(
        OracleRuntimeState state,
        int id,
        Vector2 position,
        int direction)
    {
        if (!IsActive(state, id))
            throw new InvalidOperationException(
                $"SPECIALOBJECT ${id:x2} does not own w1Companion.");
        state.SetWramByte(Direction, checked((byte)direction));
        WritePositionWord(state, Y, position.Y);
        WritePositionWord(state, X, position.X);
    }

    internal static void UpdatePosition(OracleRuntimeState state, int id, Vector2 position)
    {
        if (!IsActive(state, id))
            throw new InvalidOperationException($"SPECIALOBJECT ${id:x2} does not own w1Companion.");
        WritePositionWord(state, Y, position.Y);
        WritePositionWord(state, X, position.X);
    }

    // Native state-5 handlers prioritize forced dismount over A, then B.
    internal static CompanionRideCommand ReadRideCommand(OracleRuntimeState state, bool attackPressed, bool itemPressed)
        => state.ReadField("wForceCompanionDismount") != 0 ? CompanionRideCommand.Dismount :
            attackPressed ? CompanionRideCommand.Attack : itemPressed ? CompanionRideCommand.Dismount : CompanionRideCommand.None;

    // commonCode.s:companionGotoDismountState. Water rejects the request,
    // clearing the forced flag; successful state 6 consumes it next visit.
    internal static bool TryEnterDismount(OracleRuntimeState state)
    {
        if (state.ReadWramByte(Var38) != 0)
        {
            state.SetField("wForceCompanionDismount", 0);
            return false;
        }
        state.SpecialObjectSlotState = AnimalCompanionState.Dismounted;
        state.SetWramByte(0xd105, 0);
        return true;
    }

    internal static void DismountAnimal(OracleRuntimeState state, int id)
    {
        if (id is not (SpecialObjectId.Ricky or SpecialObjectId.Dimitri or SpecialObjectId.Moosh) || !IsActive(state, id))
            throw new InvalidOperationException($"SPECIALOBJECT ${id:x2} cannot dismount without owning w1Companion.");
        // commonCode.s:companionDismount retains the animal; Link owns its jump.
        state.SetWramByte(CompanionFlags, state.ReadWramByte(CompanionBackupFlags));
        state.SetWramByte(DamageToApply, 0);
        state.SetWramByte(InvincibilityCounter, 0);
        state.SetWramByte(KnockbackAngle, 0);
        state.SetWramByte(KnockbackCounter, 0);
        state.SetWramByte(0xd13c, 0);
        state.SetField("wForceCompanionDismount", 0);
        ReleaseMountRestrictions(state);
        state.SetField("wLinkForceState",0);state.SetField("wcc50",0);
        state.SetWramByte(Active, 1);
        state.SetWramByte(0xd109, (byte)(state.ReadWramByte(Direction) * 8));
    }

    // commonCode.s: companionDismount and companionCheckMountingComplete@stopMounting
    internal static void ReleaseMountRestrictions(OracleRuntimeState state)
    {
        state.SetField("wDisableWarpTiles", 0);
        state.SetField("wWarpsDisabled", 0);
        state.SetField("wDisableScreenTransitions", 0);
    }

    internal static void ReleaseCarried(OracleRuntimeState state, int id)
    {
        if (!IsActive(state, id))
            throw new InvalidOperationException($"SPECIALOBJECT ${id:x2} cannot release an unowned reserved slot.");
        // dimitriState2Substate1/2 clear retention, rather than deleting Dimitri.
        state.SetWramByte(Active, (byte)(state.ReadWramByte(Active) & ~2));
    }

    internal static void MarkForRoomDeletion(OracleRuntimeState state) =>
        NativeObjectEnabledState.MarkForRoomDeletion(state, Active);

    internal static void ClearMarkedForRoomDeletion(OracleRuntimeState state)
    {
        if ((state.ReadWramByte(Active) & 3) == 2)
            Clear(state, state.ReadWramByte(Id));
    }

    private static int ReadPositionWord(OracleRuntimeState state, int address) =>
        state.ReadWramByte(address) | state.ReadWramByte(address + 1) << 8;
    private static void WritePositionWord(OracleRuntimeState state, int address, float value)
    {
        int word = Mathf.FloorToInt(value * 256);
        state.SetWramByte(address, unchecked((byte)word));
        state.SetWramByte(address + 1, unchecked((byte)(word >> 8)));
    }

    internal static void Clear(OracleRuntimeState state, int id)
    {
        if (!IsActive(state, id))
            return;
        // bank0.itemDelete clears the entire $40-byte special object.
        for (int address = Active; address < Active + 0x40; address++)
            state.SetWramByte(address, 0);
    }

    // wLastAnimalMountPointY/X belong to the live save image. Mounting and
    // scrolling overwrite them; companionRespawn reads without a room guard.
    internal static Vector2 ReadLastAnimalMountPosition(
        OracleSaveData saveData) => new(saveData.LastAnimalMountX, saveData.LastAnimalMountY);

    internal static void SetLastAnimalMountPosition(
        OracleSaveData saveData,
        Vector2 position)
    {
        saveData.SetLastAnimalMountPoint(
            (byte)Mathf.FloorToInt(position.Y),
            (byte)Mathf.FloorToInt(position.X));
    }

    internal static void Remember(
        OracleRuntimeState state,
        int id,
        int group,
        int room,
        Vector2 position)
    {
        state.SetField("wRememberedCompanionId", checked((byte)id));
        state.SetField("wRememberedCompanionGroup", checked((byte)group));
        state.SetField("wRememberedCompanionRoom", checked((byte)room));
        state.SetField("wRememberedCompanionY", (byte)Mathf.FloorToInt(position.Y));
        state.SetField("wRememberedCompanionX", (byte)Mathf.FloorToInt(position.X));
    }

    internal static void RememberAfterDismount(OracleRuntimeState state,InventoryState inventory,
        int id,int group,int room,Vector2 position)
    {
        if(!ReferenceEquals(state,inventory.RuntimeState))
            throw new ArgumentException("companionDismountAndSavePosition requires the live inventory/runtime owner.",nameof(inventory));
        if(id is not (SpecialObjectId.Ricky or SpecialObjectId.Dimitri or SpecialObjectId.Moosh))throw new ArgumentOutOfRangeException(nameof(id),$"Not a dismounted animal ${id:x2}.");
        Remember(state,id,group,room,position);
        // commonCode.s: Seasons forgets a temporary animal only after saving its position.
        if(state.Game==OracleGame.Seasons && inventory.AnimalCompanion!=id && (id switch
        {
            SpecialObjectId.Ricky=>inventory.FluteIcon!=0,
            SpecialObjectId.Dimitri=>inventory.HasTreasure(TreasureId.Flippers),
            SpecialObjectId.Moosh=>(inventory.Essences&0x10)!=0,
            _=>throw new ArgumentOutOfRangeException(nameof(id),$"Not a dismounted animal ${id:x2}.")
        }))ForgetRemembered(state);
    }

    /// <summary>
    /// Clears wRememberedCompanionId without disturbing the remembered room
    /// and position bytes, matching the native field's single-byte write.
    /// </summary>
    internal static void ForgetRemembered(OracleRuntimeState state) =>
        state.SetField("wRememberedCompanionId", 0);

    // companionSpawner.s:@loadCompanionPreset overwrites only the remembered
    // ID and last-mount coordinates; the remembered room/position survive.
    internal static void InstallPreset(OracleRuntimeState state, OracleSaveData saveData, Vector2 position)
    {
        RequireSameGame(state, saveData);
        ForgetRemembered(state);
        SetLastAnimalMountPosition(saveData, position);
    }

    internal static bool TryGetRemembered(
        OracleRuntimeState state,
        int id,
        int group,
        int room,
        out Vector2 position)
    {
        var remembered = ReadRemembered(state);
        if (remembered.Id == id && remembered.MatchesRoom(group, room))
        {
            position = remembered.Position;
            return true;
        }
        position = default;
        return false;
    }

    internal static RememberedCompanion ReadRemembered(
        OracleRuntimeState state) => new(
            state.ReadField("wRememberedCompanionId"),
            state.ReadField("wRememberedCompanionGroup"),
            state.ReadField("wRememberedCompanionRoom"),
            state.ReadField("wRememberedCompanionY"),
            state.ReadField("wRememberedCompanionX"));

    internal static void RestoreRememberedFromDeathRespawn(
        OracleRuntimeState state,
        OracleSaveData saveData)
    {
        RequireSameGame(state, saveData);
        state.SetField(
            "wRememberedCompanionId",
            saveData.ReadField("wDeathRespawnBuffer.rememberedCompanionId"));
        state.SetField(
            "wRememberedCompanionGroup",
            saveData.ReadField("wDeathRespawnBuffer.rememberedCompanionGroup"));
        state.SetField(
            "wRememberedCompanionRoom",
            saveData.ReadField("wDeathRespawnBuffer.rememberedCompanionRoom"));
        state.SetField(
            "wRememberedCompanionY",
            saveData.ReadField("wDeathRespawnBuffer.rememberedCompanionY"));
        state.SetField(
            "wRememberedCompanionX",
            saveData.ReadField("wDeathRespawnBuffer.rememberedCompanionX"));
    }

    private static void RequireSameGame(OracleRuntimeState state, OracleSaveData saveData)
    {
        if (state.Game != saveData.Game)
            throw new ArgumentException("Companion runtime and saved checkpoint must belong to the same game.");
    }
}

internal readonly record struct ActiveCompanion(
    int Id,
    int Direction,
    int YFixed,
    int XFixed)
{
    internal int Y => YFixed >> 8;
    internal int X => XFixed >> 8;
    internal Vector2 Position => new(XFixed / 256f, YFixed / 256f);
}

internal readonly record struct RememberedCompanion(
    int Id,
    int Group,
    int Room,
    int Y,
    int X)
{
    internal Vector2 Position => new(X, Y);
    internal bool MatchesRoom(int group, int room) => Id != 0 && Group == group && Room == room;
}

internal enum CompanionRideCommand { None, Attack, Dismount }
