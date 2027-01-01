namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedMysteryTorchRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, root =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var link = root._scene.Player;
                world.Clear(); root._scene.Dialogue.Close();
                link.WarpTo(new(72, 48));
                var state = new LightableTorchState();
                FailIf(!world.TryCreateLightableTorch(state, 0x44), "Native torch allocation failed.");
                var torch = world.Entities<LightableTorchRoomEntity>().Single();
                var native = SharedNativeEnemyReference(rooms, link, EnemyId.Rope);
                const int part = 0xd0c0, item = 0xd700;
                native[part] = 1; native[part + 1] = PartId.LightableTorch;
                native.Word(part + 10, 72 * 256); native.Word(part + 12, 72 * 256);
                native[0xcd00] = 1; native[0xcbca] = 0;
                native.AdvanceParts();
                var app = new ApplicationValidationFixture(root);
                app.Step(1, Vector2.Zero);
                FailIf(!torch.Initialized || native[part + 4] != 1, $"{game}: native torch initialization differs.");
                FailIf(!SeedSatchelDatabase.For(rooms.AssetRoot).TryGet(ItemId.MysterySeed, out var mystery),
                    "Missing Mystery Seed.");
                // Select Ember from the actual source RNG. Nothing writes
                // the collision outcome or swaps the ITEM identity in advance.
                world.Random.RestoreState(world.Random.CaptureState() with { Rng1 = 0, Rng2 = 0 });
                var origin = new Vector2(72, 67);
                native.InitializeSeedItem(ItemId.MysterySeed, origin, 2, 0, 0);
                var seed = world.Spawn<EmberSeedEffect>(new EmberSeedSpawn(origin, Vector2I.Down, mystery, rooms.ActiveGroup));
                var requests = new List<RoomEntitySpawn>();
                seed.UpdateFrame(requests);
                FailIf(seed.MysteryEffect != 0 || native[item + 3] != 0 ||
                    seed.CollisionType != ItemCollisionType.EmberSeed, $"{game}: Mystery must choose Ember.");
                native.CheckEnemyAndPartCollisions();
                var radius = new Vector2(mystery.CollisionRadiusX, mystery.CollisionRadiusY);
                var response = torch.ApplySeedCollision(new Rect2(seed.Position - radius, radius * 2),
                    seed.Position, mystery, seed.CollisionType, requests);
                FailIf(native[item + 0x2a] == 0 || !torch.HitPending ||
                    !response.Contact || response.Effect != SeedHitResult.ActivateRandomSeed,
                    $"{game}: source torch publishes an ordinary selected-Ember item collision.");
                seed.QueueNativeCollision(response); seed.UpdateFrame(requests);
                native.AdvanceSeedItem();
                var physical = world.InspectDynamicItemSlot(item >> 8);
                FailIf(native[item + 1] != ItemId.EmberSeed || seed.SeedItem != native[item + 1] ||
                    physical?.Id != native[item + 1] || seed.NativeState != native[item + 4] ||
                    seed.FlameCounter != native[item + 6] ||
                    seed.CollisionEnabled != ((native[item + 0x24] & 0x80) != 0),
                    $"{game}: Mystery torch collision must retain the selected native Ember identity and effect.");
            });
    }
}
