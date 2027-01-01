namespace Oracles;

// INTERAC_MAKU_CUTSCENES outside a completed dungeon.
internal sealed class SeasonsRemoteMakuRoomEntity(SeasonsGameplaySession session,SeasonsDungeonEssenceDatabase data,
    SeasonsTalkNpcDatabase npcs, NativeObjectInstruction source) : CutsceneCommandHost,INativeInteractionRoomEntity,IFixedRoomEntity,IRoomEntityLifetime,
    IScreenTransitionPreloadRoomEntity, ISeasonsPaletteUpdate
{
    private const int SubId = 0x42, EssenceSnapshot = 0x7e, HasOtherEssence = 0x7f;
    private const int FifthEssenceMask = 0x10, FourthEssenceMask = 0x08;
    private NativeInteractionState _state=null!;
    private CutsceneCommandRunner _runner=null!;
    private readonly NativeScriptInputControl _input=new(session.Memory);
    private Color[,]? _background;
    private IReadOnlyDictionary<int,Color[]>? _sprites;
    private readonly OracleRoomData _room=session.Room;
    private IReadOnlyDictionary<int,Color[]>? _previousSprites;
    private bool _fading,_hiddenHud;
    internal bool Active=>!Finished&&_state[0x44]!=0;
    public Node2D? PresentationNode=>null;
    public bool Finished {get;private set;}
    public bool NativeInitializationPending=>!Finished&&_state[0x44]==0;
    public override bool DialogueOpen=>session.Dialogue.IsOpen;
    public override bool ScriptExecutionBlocked=>DialogueOpen&&!session.Dialogue.AllowsNativeScriptCommands;
    public void BindNativeInteractionSlot(int slot)
    {
        _state=new(session.Memory,slot);_state.Clear();_state[0x40]=1;_state[0x41]=source.Id;_state[SubId]=source.SubId;
        _state.Position=new(source.X,source.Y);_runner=new(this,_state);
    }
    public void ReleaseNativeInteractionSlot()
    {
        _runner.Clear();_input.Cancel();
        if(_fading)session.Transitions.CancelNativeWhiteFade(clearPresentation:true);
        if(ReferenceEquals(session.Room,_room)&&_background is not null)session.Rooms.BackgroundPalettes.Restore(_background);
        if(ReferenceEquals(session.Room,_room)&&_sprites is not null)session.Entities.SetNativeObjectPalette(_previousSprites);
        if(_hiddenHud)session.Hud.ShowStatusBar();
        _state.Clear();
    }
    public void SetTransitionDrawOffset(Vector2 offset) { }
    // The state-zero room/treasure checks precede returnIfScrollMode01Unset.
    // The controller has no OAM, but a rejected script must free its slot now.
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if(NativeInitializationPending)Advance();
        return ScreenTransitionPresentation.Hidden;
    }
    void ISeasonsPaletteUpdate.AdvancePaletteBeforeObjects()
    {
        if(!_fading||Finished)return;
        session.Transitions.AdvanceNativeWhiteFade();
        if(_hiddenHud)session.Hud.SetHiddenStatusBarFade(session.Rooms.BackgroundPalettes.Resolve(0,2),1);
    }
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)=>Advance();
    private void Advance()
    {
        if(Finished)return;
        if(_state[0x44]==0)
        {
            if(session.Save.HasRoomFlag(session.Rooms.ActiveGroup,session.RoomId,0x40))
            {Finished=true;return;}
            int subId = _state[SubId];
            if (subId == 8)
            {
                // outsideTempleOfWinter uses the acquired Rod and at least one
                // season power, without the ordinary dungeon/scroll gate.
                if (!session.Inventory.HasTreasure(TreasureId.RodOfSeasons) ||
                    (session.Inventory.ObtainedSeasons & 0x7f) == 0)
                { Finished=true; return; }
            }
            else
            {
                if (!session.Inventory.HasTreasure(TreasureId.Essence)) { Finished=true; return; }
                _state[EssenceSnapshot]=session.Inventory.Essences;
                // wc6e5 is the saved growth byte, written even on a missing dungeon bit.
                if (session.Save.WriteField("wc6e5", (byte)System.Numerics.BitOperations.PopCount((uint)_state[EssenceSnapshot])))
                    session.Save.CommitInventoryChange();
                if ((_state[EssenceSnapshot] & (1 << subId)) == 0) { Finished=true; return; }
                if((session.Memory.ReadField("wScrollMode")&1)==0)return;
            }
            _state[0x44]=1;_runner.Start(data.MakuScript);_runner.AdvanceFrame();_runner.AdvanceFrame();
            if (subId == 7) session.Save.SetMakuMapTextPresent(0x16);
            else
            {
                int stage=SeasonsNpcStoryState.MakuStage(session.Save);
                session.Memory.SetWramByte(0xcc39,(byte)stage);
                session.Save.SetMakuMapTextPresent(SeasonsNpcStoryState.MakuTextLow(session.Memory, data.Table("maku-map-text")[stage]));
            }
        }
        _runner.AdvanceFrame();
    }
    public override int ReadMemory(string binding) => binding switch
    {
        "Interaction.subid" => _state[SubId],
        "Interaction.var3f" => _state[HasOtherEssence],
        _ => throw UnsupportedCommand(binding)
    };
    public override void SetInputEnabled(bool enabled)=>_input.SetEnabled(session.Link,enabled);
    public override void OrRoomFlag(int flag)=>session.Save.SetRoomFlag(session.Rooms.ActiveGroup,session.RoomId,(byte)flag);
    public override void SetMusic(int music)
    {int selected=music==0xff?session.Sound.NativeRoomMusic:music;session.Sound.SetNativeActiveMusic(selected);session.Sound.PlayNativeSound(selected);}
    public override bool UpdateNativeHandler(string handler,CutsceneActorId? actor,int update,int frames,string payload)=>
        handler=="PaletteDone"?!session.Transitions.NativePaletteFadeActive:throw UnsupportedCommand(handler);
    public override void ShowText(int id, string message) =>
        session.Dialogue.ShowMessage(npcs.Text(id), DialogueScreenContext.Gameplay(session.Link.Position.Y,
            -session.Transitions.WorldToGameplayScreen(Vector2.Zero).Y), null, session.Memory.ReadField("wTextboxFlags"), id);
    public override void RunNativeHandler(string handler)
    {
        const string showText = "ShowMakuText:";
        if (handler.StartsWith(showText, StringComparison.Ordinal))
        {
            const int makuTextBase = 0x1700;
            int index = Convert.ToByte(handler[showText.Length..], 16);
            int id = makuTextBase | SeasonsNpcStoryState.MakuTextLow(session.Memory, index);
            ShowText(id,npcs.Text(id));
            return;
        }
        switch(handler)
        {
            case "TextboxFlags":session.Memory.SetField("wTextboxFlags",4);return;
            case "hideStatusBar":session.Hud.HideStatusBar();_hiddenHud=true;return;
            case "showStatusBar":session.Hud.ShowStatusBar();_hiddenHud=false;return;
            case "scriptHelp.seasonsFunc_15_571a, $02":
                _background=session.Rooms.BackgroundPalettes.Capture();
                _previousSprites=session.Entities.NativeObjectPalettes;
                _sprites=Enumerable.Range(0,8).ToDictionary(index=>index,index=>Enumerable.Range(0,4).Select(shade=>session.World.SpritePalettes[index,shade]).ToArray());
                session.Transitions.BeginNativeMaskedFade(Colors.Black,true,0xff,0xfe,_background,_sprites,delay:2);_fading=true;return;
            case "SpawnLeaves":
                if(session.Entities.InteractionSlotAvailable)session.Entities.AddEntity(new SeasonsMakuLeafRoomEntity(session.Entities,data,0));return;
            case "clearFadingPalettes":
                session.Transitions.CancelNativeWhiteFade();
                session.Rooms.BackgroundPalettes.Restore(_background??throw new InvalidOperationException("Remote Maku has no source palette snapshot."));
                session.Entities.SetNativeObjectPalette(_previousSprites);return;
            case "fadeinFromWhiteWithDelay, $02":session.Transitions.BeginNativeWhiteFade(false,delay:2);_fading=true;return;
            case "scriptHelp.seasonsFunc_15_5744":
                _state[HasOtherEssence] = (_state[EssenceSnapshot] & FifthEssenceMask) != 0 ? 1 : 0;
                return;
            case "scriptHelp.seasonsFunc_15_5748":
                _state[HasOtherEssence] = (_state[EssenceSnapshot] & FourthEssenceMask) != 0 ? 1 : 0;
                return;
            case "scriptHelp.seasonsFunc_15_576c":
                if (_state[SubId] == 4 && session.Entities.InteractionSlots.FindFree() >= 0)
                    session.Entities.AddEntity(new FlamesOfDestructionTrigger(session, npcs));
                return;
            default:throw UnsupportedCommand(handler);
        }
    }
    public override void ScriptEnded(){_fading=false;Finished=true;}
}
