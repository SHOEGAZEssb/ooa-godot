namespace Oracles;

/// <summary>INTERAC_MONKEY $39:$01, with the original indexed disappearance handlers.</summary>
internal sealed class MonkeyDisappearanceRoomEntity : NativeNpcRoomEntity
{
    private readonly RoomEventContext _context;
    private readonly NayruIntroEventDatabase _data;
    private readonly VignetteMonkeyRecord _record;
    private readonly Action<int> _spawnChild;
    private readonly Action<Vector2, int> _exclamation;
    private readonly Action<string, NpcCharacter> _observe;

    internal MonkeyDisappearanceRoomEntity(NpcCharacter npc, RoomEventContext context,
        NayruIntroEventDatabase data, VignetteMonkeyRecord record, Action<int> spawnChild,
        Action<Vector2,int> exclamation, Action<string,NpcCharacter> observe)
        : base(npc, context.Entities.RuntimeState, context.Player,
            index => data.Actor("Monkey").Animation(index), _ => string.Empty)
    {
        _context = context;
        _data = data;
        _record = record;
        _spawnChild = spawnChild;
        _exclamation = exclamation;
        _observe = observe;
        InitializationGraphics = () => InteractionGraphicsHeaders.For(npc.AssetRoot).Get(npc.Record.Id, npc.Record.SubId);
        InitializationGraphicsOnlyOnRoomArrival = false;
        npc.DeferNativeGraphics();
        npc.SetAnimationRate(0);
        npc.SetBlocksLink(false);
        npc.TimeWarpSolidMarked = record.Index != 9;
    }

    internal VignetteMonkeyRecord Placement => _record;
    internal int StartupDelay => ReadByte(0x47);
    internal int JumpSpeedZ => unchecked((short)(ReadByte(0x78) | ReadByte(0x79)<<8));

    private int Substate { get => ReadByte(0x45); set => WriteByte(0x45, value); }
    private int Counter1 { get => ReadByte(0x46); set => WriteByte(0x46, value); }
    private bool Tick(int address) { int value=(ReadByte(address)-1)&255; WriteByte(address,value); return value==0; }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Npc.InitializeDeferredGraphics();
        SetHighTextIndex(0x57);
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(0xc2), withTerrainEffects: true);
        Npc.SetScriptVisible(true);
        // subid1Init: the first actor creates all nine children before
        // consuming its own RNG. Their initialization is the real slot walk.
        if (_record.Index == 0)
            for (int child = _data.MonkeyChildCount; child > 0 && _context.Entities.InteractionSlotAvailable; child--)
                _spawnChild(child);

        Npc.SetStatePosition(new Vector2(_record.X, _record.Y));
        Counter1 = _record.StoneCounter;
        SetAnimation(_record.Animation);
        int random = _context.Entities.NextRandomValue() & 15;
        WriteByte(0x47, random);
        Npc.AdjustInitialAnimationCounter(random - 7);
        int jumpSpeed = _data.MonkeyJumpSpeeds[_context.Entities.NextRandomValue() & 3];
        WriteByte(0x78, jumpSpeed & 255);
        WriteByte(0x79, (jumpSpeed >> 8) & 255);
        SetSpeedZ(jumpSpeed);
        return false;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        switch (_record.Index)
        {
            case 0 or 1 or 2 or 4: UpdateHoppingMonkey(); break;
            case 3 or 6 or 7: UpdateStandingMonkey(); break;
            case 5: UpdateSurprisedMonkey(); break;
            case 8: UpdateLastMonkey(); break;
            case 9: UpdatePacingMonkey(); break;
            default: throw new InvalidOperationException("Unknown native monkey var03.");
        }
        return true;
    }

    private void Animate() => Npc.AdvanceAnimationUpdates(1);
    private void BeginDisappearing()
    {
        Counter1 = 60;
        WriteByte(0x5c, 6);
        Npc.SetScriptPaletteOverride(_data.StoneSpritePalette);
        SetZHigh(0);
        _context.Sound.PlaySound(SoundId.SndClink);
        Substate++;
        _observe("VignetteMonkeyStone", Npc);
    }

    private void WaitBeforeFlickering()
    { if (Tick(0x46)) { Counter1 = 60; Substate++; } }

    private void Flicker()
    {
        if ((_context.Entities.FrameCounter & 1) != 0) Npc.SetScriptVisible(true);
        else Npc.HideNativeSprite();
        _observe("VignetteMonkeyFlicker", Npc);
    }

    private void FlickerUntilDeletion()
    { if (Tick(0x46)) Delete(); else Flicker(); }

    private void UpdateHoppingMonkey()
    {
        switch (Substate)
        {
            case 0: Animate(); if (Tick(0x47)) Substate++; break;
            case 1:
                if (Tick(0x46)) { BeginDisappearing(); break; }
                if (AdvanceScriptedJump(0x10)) SetSpeedZ(unchecked((short)(ReadByte(0x78)|(ReadByte(0x79)<<8))));
                else _observe("VignetteMonkeyHop", Npc);
                Animate();
                break;
            case 2: WaitBeforeFlickering(); break;
            case 3: FlickerUntilDeletion(); break;
        }
    }

    private void UpdateStandingMonkey()
    {
        switch (Substate)
        {
            case 0: if (Tick(0x46)) BeginDisappearing(); else Animate(); break;
            case 1: WaitBeforeFlickering(); break;
            case 2: FlickerUntilDeletion(); break;
        }
    }

    private void UpdateSurprisedMonkey()
    {
        if (Substate == 0)
        {
            Substate++;
            WriteByte(0x5c, 2);
            Npc.SetScriptPaletteOverride(_data.BoySpritePalette);
        }
        switch (Substate)
        {
            case 1:
                if (Tick(0x46)) { Counter1=180; Substate++; Exclaim(90); }
                break;
            case 2: if (Tick(0x46)) BeginDisappearing(); break;
            case 3: WaitBeforeFlickering(); break;
            case 4: FlickerUntilDeletion(); break;
        }
    }

    private void Exclaim(int duration) => _exclamation(OracleObjectMath.ToPixelPosition(Npc.Position)+new Vector2(-8,-13),duration);

    private void UpdateLastMonkey()
    {
        switch (Substate)
        {
            case 0:
                if (Tick(0x46)) { Counter1=90; Substate++; Exclaim(60); }
                else if ((_context.Entities.FrameCounter&1)==0) Animate();
                break;
            case 1: if(Tick(0x46)) { Counter1=180; Substate++; } break;
            case 2:
                if (Tick(0x46)) BeginDisappearing();
                else if ((_context.Entities.FrameCounter&15)==0)
                { int animation=ReadByte(0x48)^1; WriteByte(0x48,animation); SetAnimation(animation); }
                break;
            case 3: WaitBeforeFlickering(); break;
            case 4:
                if (Tick(0x46)) { Counter1=30; Npc.HideNativeSprite(); Substate++; }
                else Flicker();
                break;
            case 5:
                if (Tick(0x46)) { _context.Entities.RuntimeState.SetWramByte(0xcfdf,0xff); Delete(); }
                break;
        }
    }

    private void UpdatePacingMonkey()
    {
        int band = unchecked((byte)((sbyte)ReadByte(0x4f) - 3)) < 250 ? 1 : 0;
        if (band!=ReadByte(0x7a))
        {
            WriteByte(0x7a,band); Npc.SetAnimationCounter(1); Animate();
        }
        if (Substate<4 && Tick(0x46)) { BeginDisappearing(); Substate=4; }
        switch (Substate)
        {
            case 0:
                WriteByte(0x48,8); WriteByte(0x49,8); WriteByte(0x50,ObjectSpeed.Speed100);
                Substate++; SetSpeedZ(-0x100); break;
            case 1:
                if (!AdvanceScriptedJump(0x20)) { Move(ReadByte(0x50),ReadByte(0x49)); _observe("VignetteMonkeyHop",Npc); break; }
                SetSpeedZ(-0x100);
                int hops=ReadByte(0x7c)+1; WriteByte(0x7c,hops);
                if (hops==3) { Substate++; WriteByte(0x78,16); }
                break;
            case 2:
                if (Tick(0x78))
                {
                    WriteByte(0x78,16); Substate++;
                    int direction=ReadByte(0x48)^16;
                    WriteByte(0x48,direction); WriteByte(0x49,direction);
                    SetAnimation((direction&16)!=0?3:8); SetSpeedZ(-0x100);
                    _observe("VignetteMonkeyPacing",Npc);
                }
                break;
            case 3: if(Tick(0x78)) { WriteByte(0x7c,0); Substate-=2; } break;
            case 4: WaitBeforeFlickering(); break;
            case 5: FlickerUntilDeletion(); break;
        }
    }
}
