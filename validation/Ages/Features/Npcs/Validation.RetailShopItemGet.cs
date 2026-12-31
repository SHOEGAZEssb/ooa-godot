
namespace Oracles;

public sealed partial class ValidationRoot
{
    private void CheckRetailShopItemGetBoundary()
    {
        foreach(bool batched in new[]{false,true})
        {
            ReinitializeGameplayForValidation();
            var data=new LynnaShopDatabase();
            _saveData.SetLinkedGame(false);_saveData.SetGlobalFlag(data.GlobalCanBuyFlute,false);
            for(int repeat=0;repeat<2;repeat++)
            {
                LoadValidationRoom(2,0x5e);StepGameplayUpdates(1,Vector2.Zero,batched:batched);
                var shop=_roomEvents.Get<LynnaShopEvent>();
                var item=_entities.Entities<ShopItem>().Single(stock=>stock.Record.SubId==1);
                var keeper=_entities.Entities<NpcCharacter>().Single(npc=>npc.Record.Id==0x46);
                _inventory.SetScriptedHealth(Math.Max(1,_inventory.MaxHealthQuarters-4));
                _statusBar.SynchronizeHealth();_inventory.AddRupees(999-_inventory.Rupees);
                _player.WarpTo(new(80,104));
                void Step(int count=1)=>StepGameplayUpdates(count,Vector2.Zero,batched:batched);
                void Walk(Vector2 target)
                {
                    for(int axis=0;axis<2;axis++)
                    {
                        int limit=180;
                        while(Mathf.Abs(axis==0?_player.Position.X-target.X:_player.Position.Y-target.Y)>1)
                        {
                            if(--limit==0)throw new InvalidOperationException($"Retail shop approach blocked {_player.Position}->{target}, stage{shop.Stage}.");
                            Vector2 direction=axis==0?new(Mathf.Sign(target.X-_player.Position.X),0):new(0,Mathf.Sign(target.Y-_player.Position.Y));
                            string action=direction==Vector2.Left?"move_left":direction==Vector2.Right?"move_right":direction==Vector2.Up?"move_up":"move_down";
                            StepGameplayUpdates(1,direction,[action],[action],batched:batched);
                        }
                    }
                    Step();FailIf(_collision.Collides(_player.Position),"Retail shop approach must remain on actual collision-free floor.");
                }
                void PressA(){StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"],batched:batched);Step();}
                Walk(new(80,58));Walk(new(item.ShelfPosition.X,58));_player.Face(Vector2I.Up);PressA();
                FailIf(!item.Held || !_player.IsCarryingObject,"Retail shop item must be lifted through its actual shelf geometry.");
                // the vertical$06 radius requires the ten-pixel A probe within16 pixels.
                Vector2I offset=new[]{Vector2I.Up,Vector2I.Right,Vector2I.Left,Vector2I.Down}
                    .First(direction=>!_collision.Collides(keeper.Position+(Vector2)direction*(direction.X==0?14:20)));
                Walk(new(80,58));Walk(keeper.Position+(Vector2)offset*(offset.X==0?14:20));_player.Face(-offset);
                int keeperSlot = _entities.InteractionSlot(keeper), stockSlot = _entities.InteractionSlot(item);
                int observerSlot = Enumerable.Range(keeperSlot + 1, 15 - keeperSlot).First(i => _entities.InteractionSlots.At(i) is null);
                int observedMask = -1, observations = 0;
                var observer = new NativeCategoryProbe(NativeObjectPool.Interaction, () =>
                {
                    observedMask = _runtimeState.ReadField("wDisabledObjects");
                    observations++;
                });
                _entities.InteractionSlots.Bind(observer, observerSlot);
                _entities.AddEntity(observer);
                StepGameplayUpdates(1, Vector2.Zero, ["attack"], ["attack"], batched:batched);
                FailIf(observations != 1 || observedMask != 0x81,
                    "A later interaction must see the $46 freeze on the keeper's actual A-button visit.");
                Step();
                Step(2); // product table dispatch, then showtextnonexitable
                FailIf(shop.Stage!=LynnaShopEventStage.PurchasePrompt || !_dialogue.IsOpen,
                    $"Retail keeper must offer the lifted product through the actual A-button interaction: Link{_player.Position}/{_player.FacingVector}, keeper{keeper.Position}, stage{shop.Stage}, held{item.Held}, text{_dialogue.CurrentMessage}.");
                // This helper closes the option immediately, bypassing its three closing updates.
                _dialogue.SubmitChoiceForValidation(0);Step(5);
                FailIf(item.Held || !item.Purchasing || _inventory.Rupees != 999 || _dialogue.IsOpen,
                    "$46 must release $47:$01 before its next visit takes payment.");
                Step();
                FailIf(_inventory.Rupees != 989 || _dialogue.SourceTextId != 0x004c ||
                    _runtimeState.ReadField("wLinkForceState") != 4 || _player.IsHoldingItemTwoHands,
                    "$47:$01 must pay and request state04 on the same visit as TX_004c.");
                Step(2);
                FailIf(shop.Stage!=LynnaShopEventStage.ItemText || !item.Purchasing || !_player.IsHoldingItemTwoHands ||
                    _inventory.Rupees!=989 || _runtimeState.ReadField("wDisabledObjects")!=0x81 || _runtimeState.ReadField("wMenuDisabled")!=0x80,
                    "All shopItemState3 purchases must enter state04/$01 behind native object/menu masks, including ordinary retail stock.");
                observations = 0;
                _dialogue.Close();Step();
                FailIf(observations != 0 || _entities.InteractionSlots.At(stockSlot) is not null,
                    "$47 state5 must pop the interaction pass: no later slot may run before retirement.");
                FailIf(!item.Removed || !_player.IsHoldingItemTwoHands || _runtimeState.ReadField("wDisabledObjects")!=0 || _runtimeState.ReadField("wMenuDisabled")!=0,
                    "Retail stock must clear both masks after Link's held update, without releasing the pose on that same update.");
                Step();
                FailIf(observations != 1 || observedMask != 0, "The following physical pass must resume the later sentinel with released masks.");
                FailIf(!_player.NativeNormalStateForInteraction || _player.IsHoldingItemTwoHands || shop.HasState,
                    "Retail state04 must release on its next visit after the item clears its native mask.");
                Vector2 before=_player.PrecisePosition;StepGameplayUpdates(1,Vector2.Down,batched:batched);
                FailIf(_player.PrecisePosition==before,"Retail completion must release movement through the shared owner before repeating after re-entry.");
            }
        }
        ReinitializeGameplayForValidation();
    }
}
