
namespace Oracles;

internal class SeasonsTalkNpcScriptHost : NpcInteractionCommandHost
{
    protected readonly NativeNpcRoomEntity Owner;
    protected readonly SeasonsGameplaySession Session;
    protected readonly SeasonsTalkNpcDatabase NpcData;
    // subrosianFunc_58ac/58b1 publish a page and script-pointer offset for the Head Smelter.
    protected const int FirstAssistant = 0xcfde, SecondAssistant = 0xcfdc, ScriptPointer = 0x58, FirstPage = 0xd0;
    private readonly LightableTorchState? _torches;
    internal SeasonsTalkNpcScriptHost(NativeNpcRoomEntity owner, SeasonsGameplaySession session,
        SeasonsTalkNpcDatabase data, IReadOnlyList<CutsceneCommand> commands, LightableTorchState? torches = null)
        : base(owner, session.Rooms, session.Entities, session.Dialogue, commands)
    { Owner = owner; Session = session; NpcData = data; _torches = torches; }
    public override bool GateOpen(string gate) => gate switch
    {
        "TouchIgnoringHeight" => ScriptPlayer.CheckScriptCollisionIgnoringHeight(ScriptActor.ObjectCollisionBounds),
        "ClearIgnoringHeight" => !Player.EnemyCollisionOverlaps(ScriptPlayer.EnemyContactPosition, ScriptActor.ObjectCollisionBounds),
        "RupeeDisplayUpdated" => Session.StatusBar.DisplayedRupees == Session.Inventory.Rupees,
        "HeartDisplayUpdated" => Session.StatusBar.DisplayedHealth == Session.Inventory.HealthQuarters,
        "PaletteDone" => !Session.Transitions.NativePaletteFadeActive,
        _ => base.GateOpen(gate)
    };
    public override void SetMusic(int music)
    {
        if (music == 0xff) music = Session.Sound.NativeRoomMusic;
        Session.Sound.SetNativeActiveMusic(music);
        Session.Sound.PlayNativeSound(music);
    }
    private int OldManRupeeParameter
    {
        get
        {
            const int subId = 0x42; // oldMan_rupeeValues is indexed by the live Interaction.subid.
            return NpcData.NativeTable("old-man-rupee-values")[Owner.ReadByte(subId)];
        }
    }
    public override void OrRoomFlag(int flag) => Rooms.SaveData.SetRoomFlag(Rooms.ActiveGroup, Rooms.CurrentRoom.Id, checked((byte)flag));
    public override bool IsLinkedGame => Session.Memory.ReadField("wIsLinkedGame")!=0;
    public override int ReadMemory(string binding)
    {
        if (binding.StartsWith("cfc0bit", StringComparison.Ordinal))
            return (Session.Memory.ReadField("wTmpcfc0") >> int.Parse(binding[7..])) & 1;
        if (binding == "Interaction.var38") return Owner.ReadByte(0x78);
        if(binding.Length==3 && binding[0]=='$')return Owner.ReadByte(Hex(binding));
        if (binding == "wNumTorchesLit" && _torches != null) return _torches.LitCount;
        if (binding == "wIsLinkedGame") return IsLinkedGame ? 1 : 0;
        if (binding is "wRoomStateModifier" or "wTextNumberSubstitution") return Session.Memory.ReadField(binding);
        if (binding is "$cfc0" or "$cfd0" or "$ccea") return Session.Memory.ReadWramByte(Hex(binding));
        if (binding.StartsWith("flag:", StringComparison.Ordinal)) return Rooms.SaveData.HasGlobalFlag(Hex(binding[5..])) ? 1 : 0;
        if (binding.StartsWith("treasure:", StringComparison.Ordinal)) return Rooms.SaveData.HasTreasure(Hex(binding[9..])) ? 1 : 0;
        if (binding.StartsWith("mask:", StringComparison.Ordinal))
        {
            var parts = binding.Split(':');
            if (parts[1] is "wDimitriState" or "<wDimitriState")
                return (Session.Save.ReadField("wDimitriState") & Hex(parts[2])) != 0 ? 1 : 0;
            if (parts[1] != "wSubrosiaRoomFlags+(<ROOM_SEASONS_160)") throw UnsupportedCommand(binding);
            return (Rooms.SaveData.GetRoomFlags(1, 0x60) & Hex(parts[2])) != 0 ? 1 : 0;
        }
        throw UnsupportedCommand($"read {binding}");
    }
    public override void WriteMemory(string binding,int value)
    {
        if (binding == "$d008")
        {
            ScriptPlayer.Face((Vector2I)OracleObjectMath.StrictCardinalVector(value * ObjectAngle.Right));
            return;
        }
        if(binding is "wTextIsActive" or "$cba0" && value==1){Dialogue.ResumeNativeText();return;}
        if (binding is "$cfde" or "$cfdf")
        {
            Session.Memory.SetWramByte(Hex(binding), checked((byte)value));
            return;
        }
        if(binding!="$ccea")throw UnsupportedCommand($"write {binding}");
        Session.Memory.SetWramByte(0xccea,checked((byte)value));
    }
    public override void ShowText(int textId, string message)
        =>ShowNativeText(textId,message,false);
    public override void PlaySound(int sound) => Session.Sound.PlaySound(sound);
    public override void SetActorMovementAnimation(string actor, int angle, string encodedAnimation) =>
        Owner.SetAnimation(angle / (ObjectAngle.FullTurn / 4));
    protected virtual int? TextNumber => Owner.Npc.Record is
        { Id: SeasonsInteractionId.Subrosian, SubId: SeasonsTalkNpcDatabase.SignsSubrosian }
        ? Session.Memory.TextNumber : null;
    private void ShowNativeText(int textId,string message,bool nonExitable)
    {
        if (message.Contains("\\num1", StringComparison.Ordinal) && TextNumber is int value)
            message = message.Replace("\\num1", value.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        int? position=Owner.Npc.Record.Id==0xe5?2:null;
        int flags=(position.HasValue?8:0)|(nonExitable?2:0);
        ShowNpcText(textId, message, flags, position);
    }
    public override bool TextOptionEquals(int value)
    {Dialogue.TryTakeChoiceResult(out _);return Dialogue.SelectedChoice==value;}
    public override void SetActorCollisionRadii(string actor,int radiusY,int radiusX)
    { base.SetActorCollisionRadii(actor,radiusY,radiusX);ScriptActor.SetBlocksLink(true); }
    public override void InitializeActorCollisionRadii(string actor) => SetActorCollisionRadii(actor,6,6);
    public override void RunNativeHandler(string handler)
    {
        const int state = 0x44;
        if (handler.StartsWith("State:", StringComparison.Ordinal))
        {
            Owner.WriteByte(state, Hex(handler["State:".Length..]));
            return;
        }
        // the generated ClearCfc0Bit name represents xorcfc0bit, including a zero-to-one toggle.
        if (handler.StartsWith("ClearCfc0Bit", StringComparison.Ordinal))
        {
            int mask = 1 << int.Parse(handler["ClearCfc0Bit".Length..]);
            Session.Memory.SetField("wTmpcfc0", (byte)(Session.Memory.ReadField("wTmpcfc0") ^ mask));
            return;
        }
        string[] fields = handler.Split(' ', 2);
        string[] args = fields.Length == 1 ? [] : fields[1].Split(',', StringSplitOptions.TrimEntries);
        switch (fields[0])
        {
            case "CreatePuff": Entities.TryCreatePuzzlePuff(ScriptActor.Position); return;
            case "spawninteraction" when args is ["INTERAC_PUFF", "$00", var y, var x]:
                Entities.TryCreatePuzzlePuff(new(Hex(x), Hex(y)));
                return;
            case "spawninteraction" when args.Length == 4 && CurrentCommand is { } command:
                Session.Entities.TryCreateInteraction(new SeasonsScriptInteractionSpawn(
                    args[0], Hex(args[1]), Hex(args[2]), Hex(args[3]), command.Source));
                return;
            case "signal-mittens":
                const int signal = SeasonsTalkNpcRoomEntity.MittensSignal;
                Session.Memory.SetWramByte(signal, (byte)(Session.Memory.ReadWramByte(signal) | 1));
                return;
            case "ormemory" when args is ["$d13e", var mask]:
                CompanionRuntimeState.OrScriptSignals(Session.Memory, Hex(mask));
                return;
            case "ormemory" when args is ["wDimitriState", var bits]:
                Session.Save.WriteField("wDimitriState", (byte)(Session.Save.ReadField("wDimitriState") | Hex(bits)));
                return;
            case "incstate": Owner.WriteByte(state, Owner.ReadByte(state) + 1); return;
            case "setcounter1": Owner.WriteByte(0x46,Hex(args[0]));return;
            case "nonexitabletext":
                int text=Hex(args[0]);ShowNativeText(text,Owner.Text(text),true);return;
            case "setangleandanimation": SetAngleAndAnimation(Owner, Hex(args[0])); return;
            case "setanimationfromangle": Owner.SetAnimation(Direction(ActorAngle(new("Self")))); return;
            case "setanimationfromobjectbyte": Owner.SetAnimation(Owner.ReadByte(Hex(args[0]))); return;
            case "cplinkx": Owner.WriteByte(args[0]=="Interaction.direction"?0x48:Hex(args[0]), (int)ScriptPlayer.Position.X > (int)ScriptActor.Position.X ? 1 : 0); return;
            case "addobjectbyte":
                int add=args[1].StartsWith('-')?-Hex(args[1][1..]):Hex(args[1]);
                if(args[0]=="Interaction.textID")Owner.AddTextId(add);
                else {int offset=Hex(args[0]);Owner.WriteByte(offset,Owner.ReadByte(offset)+add);}
                return;
            case "setzspeed":
                Owner.SetSpeedZ(args[0].StartsWith('-') ? -Hex(args[0][1..]) : Hex(args[0])); return;
            case "stopifroomflag80set": if (RoomFlagSet(0x80)) Owner.Delete(); return;
            case "asm15":
                if (TryGiveChildHeartReward(args[0])) return;
                switch (args[0])
                {
                    case "objectSetInvisible": Owner.Npc.HideNativeSprite(); return;
                    case "scriptHelp.getNextRingboxLevel":
                        Session.Inventory.WriteRingBoxUpgradeCapacityForText();
                        return;
                    case "scriptHelp.resetBit5ofRoomFlags":
                        Session.Save.SetRoomFlag(Rooms.ActiveGroup, Rooms.CurrentRoom.Id, OracleSaveData.RoomFlagItem, false);
                        return;
                    case "scriptHelp.stealingFeather_putLinkOnGround":
                    case "scriptHelp.moblinKeepScene_putLinkOnGround":
                        ScriptPlayer.RequestNativeState08Control(Owner);
                        ScriptPlayer.PutOnGroundForScript();
                        return;
                    case "scriptHelp.zelda_checkIfLinkFullyHealed":
                        const int fullyHealed = 0x7f; // Interaction.var3f is only written on equality.
                        if (Session.Inventory.HealthQuarters == Session.Inventory.MaxHealthQuarters)
                            Owner.WriteByte(fullyHealed, 1);
                        return;
                    case "scriptHelp.oldMan_giveRupees":
                        Session.Inventory.GiveTreasure(TreasureId.Rupees, OldManRupeeParameter);
                        return;
                    case "scriptHelp.oldMan_takeRupees":
                        const int paymentResult = 0x7f; // Interaction.var3f
                        int fee = Session.Entities.Treasures.RupeeValue(OldManRupeeParameter);
                        Owner.WriteByte(paymentResult, Session.Inventory.TryTakeRupeesUpTo(fee) ? 1 : 0);
                        return;
                    case "scriptHelp.sunkenCityBullies_lookToLink":
                    case "scriptHelp.din_animateAndLookAtLink":
                        int angle = OracleObjectMovement.Shared.RelativeAngle(ScriptActor.Position, ScriptPlayer.Position);
                        if (args[0] == "scriptHelp.sunkenCityBullies_lookToLink") Owner.WriteByte(0x49, angle);
                        int direction = Direction(angle);
                        Owner.WriteByte(0x48,direction);Owner.SetAnimation(direction);return;
                    case "scriptHelp.subrosian_checkSignsDestroyed":
                        // scriptHelper.s publishes the jump index and packed decimal count before checkabutton.
                        const int warning = 20, threat = 50, lastChance = 90, signRing = 100;
                        byte broken = Session.Save.ReadField("wTotalSignsDestroyed");
                        Session.Memory.SetField("wTmpcfc0", broken switch
                        {
                            0 => 0, < warning => 1, < threat => 2, < lastChance => 3, < signRing => 4, _ => 5
                        });
                        Session.Memory.TextNumber = broken;
                        return;
                    case "scriptHelp.subrosian_fakeReset":
                        if (Session.Menus?.FakeReset.Open() != true)
                            throw new InvalidOperationException("$30:$26 could not open MENU_FAKE_RESET ($09).");
                        return;
                    case "scriptHelp.subrosian_giveSignRing":
                        SeasonsRingReward.Spawn(Session, (int)RingId.Sign, handler);
                        return;
                    case "scriptHelp.subrosianFunc_58ac":
                    case "scriptHelp.subrosianFunc_58b1":
                        int address = args[0].EndsWith("58ac", StringComparison.Ordinal) ? FirstAssistant : SecondAssistant;
                        Session.Memory.SetWramByte(address, (byte)(FirstPage + Entities.InteractionSlots.RequireIndex(Owner)));
                        Session.Memory.SetWramByte(address + 1, ScriptPointer);
                        return;
                    case "scriptHelp.faceOppositeDirectionAsLink":
                        Owner.SetAnimation((ScriptPlayer.FacingVector == Vector2I.Up ? 0 : ScriptPlayer.FacingVector == Vector2I.Right ? 1 : ScriptPlayer.FacingVector == Vector2I.Down ? 2 : 3) ^ 2); return;
                    case "scriptHelp.dungeonWiseOldMan_setLinksInvincibilityCounterTo0":
                        ScriptPlayer.ResetEnemyInvincibility(); return;
                    case "scriptHelp.impa_checkIf4thEssenceGotten":
                        Session.Memory.SetWramByte(0xcfc0, (byte)(Rooms.SaveData.HasTreasure(TreasureId.Essence)&&(Rooms.SaveData.ReadField("wEssencesObtained") & 8) != 0 ? 0 : 1)); return;
                }
                break;
        }
        throw UnsupportedCommand(handler);
    }
    internal static void SetAngleAndAnimation(NativeNpcRoomEntity actor, int angle)
    {
        actor.WriteByte(0x49, angle);
        actor.SetAnimation(Direction(angle));
    }

    // bank0.convertAngleToDirection rounds diagonal angles clockwise.
    private static int Direction(int angle) => ((angle + ObjectAngle.Right / 2) & ObjectAngle.Mask) / ObjectAngle.Right;
    private static int Hex(string value) => Convert.ToInt32(value.TrimStart('$'), 16);
}
