
namespace Oracles;

/// <summary>Binds imported actor and memory references to live state. The runner owns instruction timing.</summary>
internal interface ICutsceneCommandHost
{
    bool DialogueOpen { get; }
    /// <summary>Stops dispatch before any wait or motion counter can advance.</summary>
    bool ScriptExecutionBlocked { get; }
    bool IsLinkedGame { get; }
    int FrameCounter { get; }
    ICutsceneCommandTraceSink? TraceSink { get; }

    /// <summary>Supplies diagnostic context during binding and execution. Clearing the runner passes null.</summary>
    void SetActiveCommandSource(CutsceneCommandSource? source);
    bool HasActorBinding(CutsceneActorId actor);
    void SetInputEnabled(bool enabled);
    void SetMenuEnabled(bool enabled);
    void SetDisabledObjects(int value);
    bool GateOpen(string gate);
    byte ReadWramByte(ushort address);
    bool MemoryEquals(string binding, int value);
    int ReadMemory(string binding);
    bool RoomFlagSet(int flag);
    int? ObtainedTradeItem { get; }
    bool TextOptionEquals(int value);
    bool TryConsumeActorButton(CutsceneActorId actor);
    void OnNativeActorButtonConsumed() { }
    void ShowText(int textId, string message);
    void ShowText(int textId, string message, int? textboxPosition);
    void ShowLoadedText();
    void SetActorTextId(string actor, int textId, string message);
    void EnterGenericNpc(string actor) { }
    void SetActorAnimation(string actor, int animation, string encodedAnimation);
    void SetActorMovementAnimation(string actor, int angle, string encodedAnimation);
    void SetActorCollisionRadii(string actor, int radiusY, int radiusX);
    void InitializeActorCollisionRadii(string actor);
    void SetActorButtonSensitive(string actor);
    bool TryRegisterActorButton(string actor, bool replace);
    void MoveActorAtSpeed(string actor, int speed, int angle);
    void SetActorCoordinates(string actor, int y, int x);
    void SetActorZ(string actor, int zFixed);
    void SetActorVisible(string actor, bool visible);
    OracleRandom ScriptRandom { get; }
    void WriteObjectByte(string actor, int address, int value);
    Vector2 GetActorPosition(CutsceneActorId actor);
    void SetActorPosition(
        CutsceneActorId actor,
        Vector2 position,
        Vector2 facingDelta,
        Vector2 movement);
    void CompleteActorTranslation(CutsceneActorId actor);
    void DeleteActor(CutsceneActorId actor);
    void WriteMemory(string binding, int value);
    /// <summary>The command always yields. Only successful allocation installs the extra wait.</summary>
    bool TrySpawnScriptTreasure(CutsceneGiveItemCommand item);
    void SpawnItem(CutsceneSpawnItemCommand item);
    void PlaySound(int sound);
    void SetMusic(int music);
    void SetGlobalFlag(int flag);
    void OrRoomFlag(int flag);
    /// <summary>The script owner's packed room position when settilehere executes.</summary>
    byte ScriptTilePosition { get; }
    /// <summary>Publishes the room change only when the tile queue accepts the write.</summary>
    bool TrySetScriptTile(byte position, byte tile);
    void RunNativeHandler(string handler);
    /// <summary>
    /// Visits start at zero. False retries the command next update. True advances the instruction and yields.
    /// </summary>
    bool UpdateNativeHandler(
        string handler,
        CutsceneActorId? actor,
        int commandUpdate,
        int frames,
        string payload);
    void ScriptEnded();
}
