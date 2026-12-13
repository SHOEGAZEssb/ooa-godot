using System.Reflection;

namespace Oracles;

public sealed partial class ValidationRoot
{
    private static readonly FieldInfo NativeObjectPass = typeof(GameRoot).GetField("_objectPass",BindingFlags.Instance | BindingFlags.NonPublic)!;
    private static readonly PropertyInfo NativeToggleCaller = NativeObjectPass.FieldType.GetProperty("ToggleOwnedUpdate")!;

    private void StageDeferredNativeObjectPassCaller()
    {
        // these references run category handlers only. Use cutscene02 for pending $04 because cutscene01
        // consumes it after the object pass.
        _entities.AddEntity(new PartMovementScratchProbe(() =>
        {
            if ((_runtimeState.ReadField("wScrollMode") & 4) == 0) return;
            object pass = NativeObjectPass.GetValue(this)!;
            NativeToggleCaller.SetValue(pass,true);
            NativeObjectPass.SetValue(this,pass);
        }));
    }
}
