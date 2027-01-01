
namespace Oracles;

// immutable imported definitions only. Event instances, command runners,
// save bindings and counters remain owned by each RoomEventController.
internal sealed class RoomEventSourceData
{
    private static readonly Lazy<RoomEventSourceData> Source = new(() => new());
    internal static RoomEventSourceData Shared => Source.Value;
    internal ImpaIntroEventDatabase Impa { get; } = new();
    internal WingDungeonCollapseDatabase WingCollapse { get; } = new();
    internal TokayInteractionDatabase Tokay { get; } = TokayInteractionDatabase.Shared;
    internal OceanInteractionDatabase Ocean { get; } = new();
    internal TokayShopDatabase TokayShop { get; } = new();
    internal WildTokayGameDatabase WildTokay { get; } = new();
    internal RickyGlovesEventDatabase Ricky { get; } = new();
    internal MooshRescueEventDatabase Moosh { get; } = new();
    internal MooshGoodbyeEventDatabase MooshGoodbye { get; } = new();
    internal LynnaShopDatabase LynnaShop { get; } = new();
    internal LynnaShopDatabase HiddenShop { get; } = new(hidden: true);
    internal LynnaShopDatabase AdvanceShop { get; } = new(advance: true);
    internal LynnaShopDatabase SyrupShop { get; } = new(syrup: true);
    internal RemoteMakuFirstEssenceDatabase MakuFirst { get; } = new();
    internal RemoteMakuSecondEssenceDatabase MakuSecond { get; } = new();
    internal RemoteMakuThirdEssenceDatabase MakuThird { get; } = new();
    internal RemoteMakuFourthEssenceDatabase MakuFourth { get; } = new();
    internal RemoteMakuFifthEssenceDatabase MakuFifth { get; } = new();
    internal RemoteMakuSixthEssenceDatabase MakuSixth { get; } = new();
    internal RemoteMakuSeventhEssenceDatabase MakuSeventh { get; } = new();
    internal RemoteMakuEighthEssenceDatabase MakuEighth { get; } = new();
    internal RemoteMakuHarpDatabase MakuHarp { get; } = new();
    internal HarpOfAgesEventDatabase HarpOfAges { get; } = new();
    internal RemoteMakuWingDungeonDatabase MakuWing { get; } = new();
}
