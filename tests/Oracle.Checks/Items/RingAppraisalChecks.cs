using Oracle.Core;

internal static class RingAppraisalChecks
{
    internal static void Verify(string directory)
    {
        foreach (var game in new[] { "ages", "seasons" })
        {
            using var source = File.OpenRead(Path.Combine(directory, $"{game}-ring-appraisal.orva"));
            using var input = new BinaryReader(source);
            Expect(input.ReadBytes(5).AsSpan().SequenceEqual("ORVA\x02"u8), "appraisal trace signature");
            var count = input.ReadByte();
            Expect(count == 6, "appraisal trace coverage");
            for (var index = 0; index < count; index++)
            {
                var balance = input.ReadUInt16();
                var accept = input.ReadByte() == 0;
                var duplicate = input.ReadBoolean();
                var countBefore = input.ReadByte();
                var ring = input.ReadByte();
                var nextText = input.ReadUInt16();
                var balanceAfter = input.ReadUInt16();
                var countAfter = input.ReadByte();
                var nativePouchEntry = input.ReadByte();
                var (appraisal, pouch, collection, wallet) = Create(balance, duplicate ? 1UL << ring : 0, countBefore, [ring]);
                Expect(appraisal.Text == 0x3004 && appraisal.Slots[0] == (ring | 0x40), "initial menu");
                appraisal.Select();
                Expect(appraisal.Text == 0x3005, "fee prompt");
                appraisal.Confirm(accept);
                if (accept)
                    Expect(appraisal.Text == nextText, "confirmation outcome");
                else
                    Expect(appraisal.Text == 0x3004, "decline returns to selection");
                Expect(collection.AppraisalCount == countAfter, "native appraisal count");
                if (accept && balance >= 20)
                {
                    Expect(wallet.Balance == balance - 20 && appraisal.Slots[0] == ring, "charge and reveal");
                    Expect(collection.Contains(ring) == duplicate && pouch.Rings.Count == 1, "reveal does not collect yet");
                    appraisal.Tick(textDismissed: true);
                    Expect(appraisal.Text == 0x3080 + ring, "ring description");
                    appraisal.Tick(textDismissed: true);
                    Expect(appraisal.Text == (duplicate ? 0x3007 : 0x3017), "duplicate/new result");
                    Expect(collection.Contains(ring) && appraisal.Slots[0] == 0xff, "remove and collect");
                    for (var update = 0; update < 40; update++)
                    {
                        appraisal.Tick(textDismissed: update == 0);
                        Expect(wallet.Balance == balance - 20 && appraisal.Stage == RingAppraisalStage.Result, "refund delay");
                    }
                    appraisal.Tick();
                    Expect(appraisal.Text == (countAfter == 100 ? 0x303c : 0x3002), "exit reason");
                    Expect(appraisal.HundredthAppraisal == (countAfter == 100), "hundredth ring");
                }
                Expect(wallet.Balance == balanceAfter, "native final wallet");
                Expect(nativePouchEntry == 0xff ? pouch.Rings.Count == 0 : pouch.Rings.SequenceEqual([ring]), "native final pouch");
            }
            var known = new RingCollection();
            known.Restore(new(5, 2));
            var ringBox = new RingBox();
            ringBox.Restore(new(2, 0), known);
            var list = new RingList(known, ringBox);
            var listCommands = input.ReadByte();
            Expect(listCommands == 12, "native ring-list coverage");
            for (var index = 0; index < listCommands; index++)
            {
                var key = input.ReadByte();
                list.Input((DPad)(key & 0xf0), (key & 1) != 0, (key & 2) != 0, (key & 4) != 0);
                Expect(list.SelectingRing == input.ReadBoolean() && list.BoxIndex == input.ReadByte() &&
                    ringBox.Slots.SequenceEqual(input.ReadBytes(3)), "native assignment and box navigation");
            }
            Expect(list.Closed, "native B returns to box then exits");
            Expect(source.ReadByte() < 0, "no trailing trace data");
        }

        var (tutorial, firstPouch, firstCollection, firstWallet) = Create(0, 0, 0, [0], tutorial: true);
        tutorial.Cancel();
        Expect(tutorial.Text == 0x3012, "first appraisal cannot be skipped");
        tutorial.Select();
        Expect(tutorial.Text == 0x3011, "free introductory prompt");
        tutorial.Confirm(true);
        tutorial.Tick(true);
        tutorial.Tick(true);
        Expect(tutorial.Stage == RingAppraisalStage.Closed && firstPouch.Rings.Count == 0 &&
            firstCollection.Contains(0) && firstCollection.AppraisalCount == 1 && firstWallet.Balance == 0,
            "first appraisal registers Friendship Ring free and closes immediately");

        VerifyCounterScene();

        // Slot positions remain stable within the visit; reopen packs the pending pouch again.
        var (menu, pending, owned, funds) = Create(50, 0, 0, Enumerable.Range(0, 17).Select(index => (byte)index).ToArray());
        menu.Move(DPad.Left);
        Expect(menu.Page == 1 && menu.Cursor == 15 && menu.Slots[15] == 0xff, "wrap to previous page, empty slot");
        menu.Select();
        Expect(menu.Stage == RingAppraisalStage.SelectRing, "empty slot is not selectable");
        menu.NextPage();
        menu.Select();
        menu.Confirm(true);
        menu.Tick(true);
        menu.Tick(true);
        menu.Tick(true);
        for (var tick = 0; tick < 40; tick++)
            menu.Tick();
        Expect(menu.Slots[0] == 0xff && menu.Slots[1] == 0x41 && owned.Contains(0) && pending.Rings.Count == 16,
            "appraisal leaves a hole instead of moving the next slot");
        menu.Cancel();
        var reopened = new RingAppraisal(pending, owned, funds);
        Expect(reopened.Pages == 1 && reopened.Slots[0] == 0x41, "reopening repacks the pouch");
    }

    private static void VerifyCounterScene()
    {
        var pending = new UnappraisedRings();
        var collection = new RingCollection();
        var box = new RingBox();
        var wallet = new RupeeWallet();
        byte introduced = 0;
        var counter = RingCounterVisit.Admit(
            [new(RoomObjectKind.PositionedInteraction, 0x89, 0, 0x28, 0x50, 0, 0, 1, RoomObjectEvent.Any, false)],
            pending, collection, box, wallet, flag => introduced = flag)!;
        var atCounter = new WalkingPosition(0x5000, 0x4000);
        Expect(!counter.TryTalk(atCounter, 2, false), "talk requires facing the native placement");
        Expect(counter.TryTalk(atCounter, 0, false) && counter.Choice == 0x3000, "fresh counter conversation");
        counter.Choose(1);
        counter.Tick(atCounter);
        Expect(counter.Choice == 0x303a, "repeating the explanation uses the original shorter prompt");
        counter.Choose(0);
        counter.Tick(atCounter);
        Expect(counter.Text == 0x303b, "first gift announcement");
        counter.Tick(atCounter, textClosed: true);
        counter.Tick(atCounter);
        Expect(counter.Text == 0x0457 && box.Level == 1, "ring box gift");
        counter.Tick(atCounter, textClosed: true);
        Expect(counter.Text == 0x303f, "friendship gift announcement");
        counter.Tick(atCounter, textClosed: true);
        counter.Tick(atCounter);
        Expect(counter.Text == 0x0454 && pending.Rings.SequenceEqual([(byte)0]), "friendship gift");
        counter.Tick(atCounter, textClosed: true);
        Expect(counter.Text == 0x3033, "the ring needs appraisal");
        counter.Tick(atCounter, textClosed: true);
        var appraisal = counter.Appraisal!;
        appraisal.Select();
        appraisal.Confirm(true);
        counter.Tick(atCounter, textClosed: true);
        counter.Tick(atCounter, textClosed: true);
        Expect(collection.Contains(0) && pending.Rings.Count == 0 && wallet.Balance == 0, "always free on the first visit");
        for (var tick = 0; tick < 11; tick++)
            counter.Tick(atCounter);
        Expect(counter.Text == 0x3013, "resume the script after the first menu");
        counter.Tick(atCounter, textClosed: true);
        var list = counter.List!;
        list.Input(DPad.None, true, false, false);
        list.Input(DPad.None, true, false, false);
        list.Input(DPad.None, false, true, false);
        counter.Tick(atCounter);
        for (var tick = 0; tick < 11; tick++)
            counter.Tick(atCounter);
        Expect(counter.Text == 0x3008 && box.Slots.SequenceEqual([(byte)0]), "list assigns the new Friendship Ring");
        counter.Tick(atCounter, textClosed: true);
        Expect(!counter.Active && introduced == RingCounterVisit.IntroducedFlag, "first visit unlocks ordinary service");
        Expect(counter.TryTalk(atCounter, 0, true) && counter.Choice == 0x3003, "return route");
        counter.Choose(0);
        counter.Tick(atCounter);
        Expect(counter.Appraisal is null && counter.Text == 0x3014, "empty appraisal does not open a menu");
        counter.Tick(atCounter, textClosed: true);
        counter.Tick(atCounter);
        Expect(!counter.Active, "empty appraisal returns control");
    }

    private static (RingAppraisal, UnappraisedRings, RingCollection, RupeeWallet) Create(ushort balance, ulong owned, byte total, byte[] rings, bool tutorial = false)
    {
        var wallet = new RupeeWallet();
        wallet.Load(balance);
        var pouch = new UnappraisedRings();
        pouch.Restore(rings);
        var collection = new RingCollection();
        collection.Restore(new(owned, total));
        return (new(pouch, collection, wallet, tutorial), pouch, collection, wallet);
    }

    private static void Expect(bool condition, string detail)
    {
        if (!condition)
            throw new InvalidDataException($"Ring appraisal mismatch: {detail}.");
    }
}
