using Oracle.Core;

internal static class RingEquipmentChecks
{
    internal static void Verify(string directory)
    {
        foreach (var game in Enum.GetValues<Game>())
        {
            var name = game.ToString().ToLowerInvariant();
            using var rulesFile = File.OpenRead(Path.Combine(directory, name + "-ring-equipment.orer"));
            var rules = RingEquipmentRules.Read(rulesFile, game);
            using var cases = File.OpenRead(Path.Combine(directory, name + "-ring-equipment.oret"));
            using var reader = new BinaryReader(cases);
            Expect(reader.ReadBytes(5).AsSpan().SequenceEqual("ORET\x02"u8), "trace header");
            var owned = new RingCollection();
            owned.Add(RingContactEffects.GreenLuck);
            owned.Add(0);
            var box = new RingBox();
            box.Restore(new(2, 0x01001b), owned);
            var page = new RingEquipmentMenu(box, rules);
            page.Open();
            for (var index = 0; index < 7; index++)
            {
                var cursor = reader.ReadByte();
                var key = reader.ReadByte();
                var boxing = reader.ReadBoolean();
                var active = reader.ReadByte();
                for (var step = 0; step < 21 && page.Cursor != cursor; step++)
                    page.Tick(DPad.Right, ItemButtons.None);
                Expect(page.Cursor == cursor, "reachable equipment cursor");
                page.Tick(DPad.None, (ItemButtons)key, boxing);
                Expect((box.Active ?? 0xff) == active, "native ring toggle");
            }

            var worn = new RingBox();
            worn.Restore(new(2, 0x01001b, 0x1b), owned);
            var list = new RingList(owned, worn);
            list.Input(DPad.None, true, false, false);
            list.Input(DPad.Right, false, false, false);
            list.Input(DPad.None, true, false, false);
            Expect(worn.Active == RingContactEffects.GreenLuck, "worn ring remains while editing");
            list.Input(DPad.None, false, true, false);
            Expect(worn.Active is null, "closing the list clears a removed worn ring");

            for (var index = 0; index < 3; index++)
            {
                var ring = reader.ReadByte();
                var damage = reader.ReadByte();
                _ = reader.ReadByte(); // native raw invincibility, before the queued protection clock
                var protection = reader.ReadByte();
                var angle = reader.ReadByte();
                var knockback = reader.ReadByte();
                var source = new LinkHit(0xfc, angle, protection, knockback, EnemyContact.Body);
                var modified = RingContactEffects.BladeTrap(source, ring == 0xff ? null : ring);
                Expect(modified == source with { RawDamage = damage }, "native damage and unchanged recoil");
                var vitality = new LinkVitality();
                vitality.QueueHit(modified);
                vitality.BeginTick();
                Expect(vitality.Health == reader.ReadByte(), "native health after applying the damage byte");
            }
            Expect(cases.ReadByte() == -1, "unexpected trailing trace data");
        }
    }

    private static void Expect(bool condition, string detail)
    {
        if (!condition)
            throw new InvalidDataException($"Ring equipment mismatch: {detail}.");
    }
}
