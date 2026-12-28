namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsLinkedImpaDebugAdmissionRom() =>
        WithGameplayCheckpoint(OracleGame.Seasons, (root, _) =>
        {
            var session = root._seasonsGameplay!;
            var save = session.Save;
            save.SetLinkedGame(true);
            foreach (bool hasSecondEssence in new[] { false, true })
            foreach (bool alreadyAsked in new[] { false, true })
            {
                if (hasSecondEssence) session.Inventory.GiveTreasure(TreasureId.Essence, 1);
                save.SetGlobalFlag(SeasonsGlobalFlag.ImpaAskedToSaveZelda, alreadyAsked);
                var rom = new BraceletRom(session.Room, session.Link.Position, 2, session.Inventory.ActiveRing,
                    game: OracleGame.Seasons);
                rom.LoadSave(save);
                rom.SetNativeByte(0xcc01, 1);
                rom.SetNativeByte(0xcc49, 0); rom.SetNativeByte(0xcc4c, 0xb6);
                rom.SetNativeByte(0xd240, 1); rom.SetNativeByte(0xd241, 0x9d); rom.SetNativeByte(0xd242, 4);
                rom.AdvanceInteractions(session.FrameCounter);
                bool rescue = rom.ReadNativeByte(0xd240) != 0;
                FailIf(rescue != (hasSecondEssence && !alreadyAsked) ||
                    rescue == SeasonsGameplaySession.SupportsDebugCheckpoint(save, 0, 0xb6),
                    $"impa.s:$9d:$04 debug admission must follow native state 0, Essence2={hasSecondEssence}, asked={alreadyAsked}.");
            }
        });
}
