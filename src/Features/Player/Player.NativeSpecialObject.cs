namespace Oracles;

public partial class Player
{
    private const byte CutsceneLinkId = SpecialObjectId.LinkCutscene, OverrideBit = 0x80;
    private const int LinkIdAddress = 0xd001, LinkSubIdAddress = 0xd002, LinkStateAddress = 0xd004;

    // The managed active dispatch owns normal, transformed and mounted Link.
    // Native ID-override handlers (path, dance, rescue walk, Tokay theft)
    // already publish the live ID in their actual WRAM dispatch registers.
    // Generic script-controlled presentation still has no authoritative
    // special-object ID and must remain unresolved rather than assume $08.
    internal int? NativeDispatchId
    {
        get
        {
            if (_activeTransformation != 0) return _activeTransformation;
            if (_companionRideControlled) return SpecialObjectId.LinkRidingAnimal;
            int explicitId = _inventory.RuntimeState.ReadWramByte(LinkIdAddress);
            if (explicitId != 0 || NativeExternalIdPending || NativeControlledIdPending) return explicitId;
            if (NativeCutsceneControlled && !NativeNormalFreezeActive) return null;
            return SpecialObjectId.Link;
        }
    }

    // Some original special-object handlers are driven by their existing
    // room/foreground owners. The shared dispatcher still owns the ID
    // register and its pending override; do not retire it at presentation
    // release or at the start of a source-room fade.
    private object? _externalNativeLinkOwner;
    private byte _externalNativeIdRequest;

    // setLinkIDOverride publishes the cleared state/substate and the
    // requested subtype before updateSpecialObjects admits the new ID.
    // The old physical identity remains valid while this request owns WRAM.
    private bool NativeExternalIdPending => _externalNativeLinkOwner is not null &&
        _externalNativeIdRequest != 0 && _activeTransformation == 0 && !_companionRideControlled &&
        _inventory.RuntimeState.ReadField("wLinkIDOverride") == _externalNativeIdRequest;

    // A register-owned handler drives the same source override through its own
    // special-object dispatch. The original current ID remains valid
    // while the request clears state/substate and selects the next subtype.
    private bool NativeControlledIdPending => _cutsceneControlOwner is IRegisterNativeLinkHandler &&
        (_inventory.RuntimeState.ReadField("wLinkIDOverride") & OverrideBit) != 0;

    internal void RequestExternalNativeLinkId(object owner, int id, int subid = 0)
    {
        _externalNativeLinkOwner = owner;
        _externalNativeIdRequest = (byte)(OverrideBit | id);
        RequestNativeLinkId(id);
        _inventory.RuntimeState.SetWramByte(LinkSubIdAddress, (byte)subid);
    }

    internal void ConsumeExternalNativeLinkId()
    {
        if (_externalNativeIdRequest == 0) return;
        var memory = _inventory.RuntimeState;
        int request = memory.ReadField("wLinkIDOverride");
        byte expected = _externalNativeIdRequest;
        _externalNativeIdRequest = 0;
        if (request != expected) return; // a later native request owns the register.
        memory.SetField("wLinkIDOverride", 0);
        memory.SetWramByte(LinkIdAddress, (byte)(request & ~OverrideBit));
        CompleteSummonedWarpState();
        if (request == OverrideBit) _externalNativeLinkOwner = null;
    }

    internal void ClearExternalNativeLinkIdentity(object? owner = null)
    {
        if (_externalNativeLinkOwner is null ||
            owner is not null && !ReferenceEquals(owner, _externalNativeLinkOwner)) return;
        var memory = _inventory.RuntimeState;
        if (_externalNativeIdRequest != 0 && memory.ReadField("wLinkIDOverride") == _externalNativeIdRequest)
            memory.SetField("wLinkIDOverride", 0);
        _externalNativeIdRequest = 0;
        _externalNativeLinkOwner = null;
        memory.SetWramByte(LinkIdAddress, SpecialObjectId.Link);
        memory.SetWramByte(LinkSubIdAddress, 0);
    }

    // setLinkIDOverride clears the requested object's state immediately; the
    // special-object dispatcher consumes the ID on its following visit.
    internal void RequestNativeLinkId(int id)
    {
        var memory = _inventory.RuntimeState;
        memory.SetField("wLinkIDOverride", (byte)(OverrideBit | id));
        ClearNativeDispatchPayload();
    }

    private void ClearNativeDispatchPayload()
    {
        // setLinkID and setLinkIDOverride both clear these four bytes.
        for (int offset = 2; offset <= 5; offset++) _inventory.RuntimeState.SetWramByte(0xd000 + offset, 0);
    }

    private void ClearNativeNormalSubstate()
    {
        // initLinkState resets substate and var35, not the retained subtype.
        NativeLinkSubstate = 0;
        PublishNativeFlipperStroke(0);
    }
}
