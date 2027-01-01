namespace Oracles;

/// <summary>Observes the real active-save boundary only in validation sessions.</summary>
public abstract partial class ValidationGameRoot : GameRoot
{
    internal int SaveWriteRequests { get; private set; }

    protected override SaveResult SaveActiveFile()
    {
        SaveWriteRequests++;
        return base.SaveActiveFile();
    }

    internal override void InitializeTransientSession(OracleSaveData save, AgesRoomSessionResources? resources = null)
    {
        SaveWriteRequests = 0;
        base.InitializeTransientSession(save, resources);
    }
}
