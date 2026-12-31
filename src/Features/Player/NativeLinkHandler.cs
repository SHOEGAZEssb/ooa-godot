namespace Oracles;

// The source handler supplies its admitted state and the physical registers
// it actually models. A null value means unknown, not a cleared register.
internal readonly record struct ExternalNativeLinkDispatch(
    int State, int Substate, int? Counter = null, bool OwnsPlanarMotion = false,
    int? Angle = null, int? Speed = null, int? VerticalSpeed = null, int? RelatedActorPage = null);

internal interface IExternalNativeLinkHandler
{
    ExternalNativeLinkDispatch? ObserveNativeDispatch(int subtype, int overrideRequest);
    bool PublishesSubtypeWithoutDispatch => false;
    bool RetainsWallsDuringHandoff => false;
    bool RetainsPendingAppearance(int subtype) => false;
    bool PublishesAppearance(ExternalNativeLinkDispatch? dispatch, bool pending, int? state) => dispatch.HasValue;
}

// A room-owned handler can drive the live special-object register instead
// of requesting the external dispatcher. These are source behavior policies,
// not a classification of the room event or its presentation.
internal interface IRegisterNativeLinkHandler
{
    bool PublishesNativeCounter { get; }
    bool PublishesAppearance(int subtype, int overrideRequest, int? state);
    bool RetainsMotion(int? id, int? subtype, bool pending);
    bool AdvancesStationaryInputOnLanding { get; }
}
