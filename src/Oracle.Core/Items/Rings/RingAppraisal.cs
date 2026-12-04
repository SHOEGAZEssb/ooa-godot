namespace Oracle.Core;

public enum RingAppraisalStage : byte
{
    SelectRing, Confirm, Name, Description, Result, ExitMessage, Closed,
}

/// <summary>One appraisal session. Empty menu slots stay in place until the next visit.</summary>
public sealed class RingAppraisal
{
    private const byte Empty = 0xff;
    private const ushort Price = 20;
    private const ushort DuplicateRefund = 30;
    private const int PageSize = RingGridCursor.PageSize;
    private readonly RingGridCursor _cursor;
    private readonly UnappraisedRings _pouch;
    private readonly RingCollection _collection;
    private readonly RupeeWallet _wallet;
    private readonly byte[] _slots;
    private readonly bool _tutorial;
    private bool _encourageAppraisal;
    private bool _duplicate;
    private int _delay;
    private bool _textDismissed;
    private ushort _exitText;
    private int _remaining;

    internal RingAppraisal(UnappraisedRings pouch, RingCollection collection, RupeeWallet wallet, bool tutorial = false)
    {
        if (pouch.Rings.Count == 0)
            throw new InvalidOperationException("Appraisal requires an unappraised ring.");
        (_pouch, _collection, _wallet, _tutorial) = (pouch, collection, wallet, tutorial);
        _remaining = pouch.Rings.Count;
        _cursor = new((_remaining + PageSize - 1) / PageSize);
        _slots = new byte[Pages * PageSize];
        Array.Fill(_slots, Empty);
        for (var index = 0; index < _remaining; index++)
            _slots[index] = (byte)(pouch.Rings[index] | 0x40);
    }

    public RingAppraisalStage Stage { get; private set; }
    public int Page => _cursor.Page;
    public int Cursor => _cursor.Index;
    public int Pages => _cursor.Pages;
    public byte SelectedRing { get; private set; } = Empty;
    public bool HundredthAppraisal { get; private set; }

    public ushort Text => Stage switch
    {
        RingAppraisalStage.SelectRing => (ushort)(_encourageAppraisal ? 0x3012 : 0x3004),
        RingAppraisalStage.Confirm => (ushort)(_tutorial ? 0x3011 : 0x3005),
        RingAppraisalStage.Name => 0x301c,
        RingAppraisalStage.Description => (ushort)(0x3080 + SelectedRing),
        RingAppraisalStage.Result => (ushort)(_duplicate ? 0x3007 : 0x3017),
        RingAppraisalStage.ExitMessage => _exitText,
        _ => 0,
    };

    /// <summary>Appraisal slots use bit 6 to hide the ring's identity, and FF for an empty slot.</summary>
    public ReadOnlySpan<byte> Slots => _slots.AsSpan(Page * PageSize, PageSize);

    /// <summary>Move through the two eight-slot rows and across page boundaries.</summary>
    public void Move(DPad direction)
    {
        if (Stage != RingAppraisalStage.SelectRing)
            return;
        _cursor.Move(direction);
    }

    /// <summary>Cycle pages and reset to the first slot.</summary>
    public void NextPage()
    {
        if (Stage != RingAppraisalStage.SelectRing)
            return;
        _cursor.NextPage();
    }

    /// <summary>Advance the highlighted ring to the fee confirmation.</summary>
    public void Select()
    {
        if (Stage != RingAppraisalStage.SelectRing || Slots[Cursor] == Empty)
            return;
        SelectedRing = (byte)(Slots[Cursor] & 0x3f);
        Stage = RingAppraisalStage.Confirm;
    }

    /// <summary>Charge and reveal the ring only for an accepted, affordable appraisal.</summary>
    public void Confirm(bool accept)
    {
        if (Stage != RingAppraisalStage.Confirm)
            return;
        if (!accept)
        {
            _encourageAppraisal = false;
            Stage = RingAppraisalStage.SelectRing;
            return;
        }
        if (!_tutorial && !_wallet.TrySpend(Price))
        {
            FinishWith(0x3006);
            return;
        }

        _collection.CountAppraisal();
        _slots[_cursor.AbsoluteIndex] = SelectedRing;
        Stage = RingAppraisalStage.Name;
    }

    /// <summary>Close the menu without changing the pending pouch.</summary>
    public void Cancel()
    {
        if (Stage != RingAppraisalStage.SelectRing)
            return;
        if (_tutorial)
            _encourageAppraisal = true;
        else
            Stage = RingAppraisalStage.Closed;
    }

    /// <summary>Advance a completed text or one update of the original post-text delay.</summary>
    public void Tick(bool textDismissed = false)
    {
        switch (Stage)
        {
            case RingAppraisalStage.Name when textDismissed:
                Stage = RingAppraisalStage.Description;
                break;
            case RingAppraisalStage.Description when textDismissed:
                var slot = _cursor.AbsoluteIndex;
                var pouchIndex = 0;
                for (var index = 0; index < slot; index++)
                    if (_slots[index] != Empty)
                        pouchIndex++;
                _pouch.RemoveAt(pouchIndex);
                _slots[slot] = Empty;
                _remaining--;
                _duplicate = !_collection.Add(SelectedRing);
                if (_tutorial)
                    Stage = RingAppraisalStage.Closed;
                else
                    SetDelay(RingAppraisalStage.Result, 40);
                break;
            case RingAppraisalStage.Result when DelayExpired(textDismissed):
                if (_duplicate)
                    _wallet.Credit(DuplicateRefund);
                if (_collection.AppraisalCount == 100)
                {
                    HundredthAppraisal = true;
                    FinishWith(0x303c);
                }
                else if (_remaining == 0)
                    FinishWith(0x3002);
                else
                    Stage = RingAppraisalStage.SelectRing;
                break;
            case RingAppraisalStage.ExitMessage when DelayExpired(textDismissed):
                Stage = RingAppraisalStage.Closed;
                break;
        }
    }

    private void FinishWith(ushort text)
    {
        _exitText = text;
        SetDelay(RingAppraisalStage.ExitMessage, 60);
    }

    private void SetDelay(RingAppraisalStage stage, int updates)
    {
        Stage = stage;
        _delay = updates;
        _textDismissed = false;
    }

    private bool DelayExpired(bool dismissed)
    {
        _textDismissed |= dismissed;
        return _textDismissed && _delay-- == 0;
    }
}
