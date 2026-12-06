
namespace Oracles;

internal interface ITalkTarget
{
    bool TryRunTalkScript(NpcInteractionTarget target, Player player, DialogueBox dialogue) => false;
    NpcCharacter? FindTalkTarget(Player player);
}
