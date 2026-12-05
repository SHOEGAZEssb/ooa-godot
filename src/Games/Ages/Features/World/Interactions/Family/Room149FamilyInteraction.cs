
namespace Oracles;

/// <summary>
/// Shared runtime state for INTERAC_BOY $3c:$0e, INTERAC_MALE_VILLAGER
/// $3a:$0c, INTERAC_PAST_GUY $43:$06, and their INTERAC_BALL $95 in room
/// 1:49. The original actors synchronize through cfd3, so modeling them as
/// independent generic NPCs would lose both the catch timing and stone gate.
/// </summary>
internal sealed class Room149FamilyInteraction(OracleSaveData? save, Room149FamilyDatabase database)
{
    private const int D7EssenceMask = 0x40;
    private const int VeranRoomGroup = 4;
    private const int VeranRoom = 0xfc;
    private const byte VeranDefeatedMask = 0x80;

    private int _boyCounter;
    private int _fatherCounter;
    private ScriptPhase _boyPhase;
    private ScriptPhase _fatherPhase;
    private int _ballSignal;

    public void UpdateBoy(NpcCharacter boy, RoomEntityFrame frame)
    {
        if (State == FamilyState.FatherStone)
        {
            // boyRunSubid0e calls interactionAnimate2Times while var03 is 1.
            boy.AdvanceAnimationUpdates(2);
        }
        else if (--_boyCounter == 0)
        {
            if (_boyPhase == ScriptPhase.SetAnimation)
            {
                boy.SetScriptAnimation(database.Visual("boy").Animation);
                _boyPhase = ScriptPhase.Throw;
                _boyCounter = 30;
            }
            else
            {
                // loadNextAnimationFrameAndMore parameter $02 writes cfd3 and
                // forces the next animation frame on the same update.
                boy.ForceNextAnimationFrame();
                _ballSignal = 2;
                _boyPhase = ScriptPhase.SetAnimation;
                _boyCounter = 90;
            }
        }

        boy.PreventPlayerPassing(frame.Player);
        boy.UpdateDrawPriority(frame.Player.Position);
    }

    public void UpdateFather(NpcCharacter father, RoomEntityFrame frame)
    {
        if (State != FamilyState.FatherStone && --_fatherCounter == 0)
        {
            if (_fatherPhase == ScriptPhase.SetAnimation)
            {
                father.SetScriptAnimation(
                    database.Visual("father-throw").Animation);
                _fatherPhase = ScriptPhase.Throw;
                _fatherCounter = 30;
            }
            else
            {
                // The father's helper writes cfd3=$01 after its 60+30 waits.
                father.ForceNextAnimationFrame();
                _ballSignal = 1;
                _fatherPhase = ScriptPhase.SetAnimation;
                _fatherCounter = 90;
            }
        }

        father.PreventPlayerPassing(frame.Player);
        father.UpdateDrawPriority(frame.Player.Position);
    }

    public void UpdateObserver(NpcCharacter observer, RoomEntityFrame frame)
    {
        if (State != FamilyState.FatherStone)
            observer.AdvanceAnimationUpdates(1);
        observer.PreventPlayerPassing(frame.Player);
        observer.UpdateDrawPriority(frame.Player.Position);
    }

    public void UpdateBall(Room149Ball ball)
    {
        if (_ballSignal != 0 && ball.Idle)
        {
            ball.Launch(_ballSignal);
            _ballSignal = 0;
            // @substate0 installs the angle and Z speed, then returns. Motion
            // begins when the ball handler next runs in @substate1.
            return;
        }
        ball.UpdateFrame();
    }

    internal FamilyState State => save?.HasRoomFlag(VeranRoomGroup, VeranRoom, VeranDefeatedMask) == true
        ? FamilyState.PlayingAfterVeran
        : ((save?.ReadWramByte(AgesWramAddress.wEssencesObtained) ?? 0) & D7EssenceMask) != 0
            ? FamilyState.FatherStone : FamilyState.PlayingBeforeD7;

    internal void ApplyNpcState(NpcCharacter actor, FamilyState state)
    {
        bool stone = state == FamilyState.FatherStone;
        bool afterVeran = state == FamilyState.PlayingAfterVeran;
        switch (actor.Record.Id)
        {
            case 0x3c:
                _boyPhase = ScriptPhase.Throw;
                _boyCounter = 30;
                _ballSignal = 0;
                actor.Position = new Vector2(stone ? 0x48 : 0x78, 0x48);
                actor.SetScriptPaletteOverride(null);
                actor.SetScriptAnimation(database.Visual("boy").Animation);
                int text = stone ? 0x251b : afterVeran ? 0x251e : 0x251d;
                actor.SetDialogue(text, database.Text(text), canFace: false, textPosition: stone ? 2 : 0);
                break;
            case 0x3a:
                _fatherPhase = ScriptPhase.SetAnimation;
                _fatherCounter = 60;
                actor.Position = new Vector2(0x38, 0x48);
                actor.SetBasePalette(stone ? 6 : actor.BaseRecord.Palette);
                actor.SetScriptPaletteOverride(stone ? database.StonePalette : null);
                actor.SetScriptAnimation(database.Visual(stone ? "father-stone" : "father-default").Animation);
                int fatherText = afterVeran ? 0x1443 : 0x1442;
                actor.SetDialogue(stone ? 0 : fatherText, stone ? string.Empty : database.Text(fatherText), canFace: false);
                break;
            case 0x43:
                actor.Position = new Vector2(0x78, 0x28);
                actor.SetBasePalette(stone ? 6 : actor.BaseRecord.Palette);
                actor.SetScriptPaletteOverride(stone ? database.StonePalette : null);
                actor.SetScriptAnimation(stone ? actor.BaseRecord.DownAnimation : database.Visual("observer").Animation);
                actor.SetDialogue(stone ? 0 : 0x1712, stone ? string.Empty : database.Text(0x1712), canFace: false);
                break;
            default:
                throw new InvalidOperationException($"Room $1:$49 has no family handler for ${actor.Record.Id:x2}.");
        }
    }
}

internal enum ScriptPhase
{
    SetAnimation,
    Throw
}

internal enum FamilyState
{
    PlayingBeforeD7,
    FatherStone,
    PlayingAfterVeran
}
