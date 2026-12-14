using AutoDuty.Logging;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using ECommons.Throttlers;

namespace AutoDuty.Helpers
{
    using System;
    using System.Runtime.InteropServices;
    using FFXIVClientStructs.FFXIV.Client.Game.UI;

    // Rolls on a chest whose loot is one identical item per party member (the reward chest of The Merchant's Tale (Advanced)) so that
    // everyone gets one: the party is ordered by entity id (lowest first), the chest's copies of an item by their index in the chest,
    // and the n-th player Needs the n-th copy and Passes on the others.
    internal static unsafe class LootSplitHelper
    {
        // Loot::RollItem(Loot*, RollResult, uint itemIndex), found the same way as LazyLoot (PunishXIV, updated 2026-12-08) finds it
        private const string RollItemSignature = "41 83 F8 ?? 0F 83 ?? ?? ?? ?? 48 89 5C 24 08";
        // retry interval for interacting and rolling; same as Interactable's interact throttle
        private const int RetryIntervalMs = 1000;

        private delegate void RollItemDelegate(Loot* loot, RollResult option, uint itemIndex);
        private static RollItemDelegate? rollItem;
        private static bool rollItemMissing;

        private static bool TryGetRollItem(out RollItemDelegate? function)
        {
            if (rollItem == null && !rollItemMissing)
            {
                try
                {
                    rollItem = Marshal.GetDelegateForFunctionPointer<RollItemDelegate>(Svc.SigScanner.ScanText(RollItemSignature));
                }
                catch (Exception ex)
                {
                    rollItemMissing = true;
                    ADLogging.Error($"SplitLoot: the game's roll function was not found, not rolling: {ex.Message}");
                }
            }
            function = rollItem;
            return function != null;
        }

        private static bool IsFromChest(in LootItem item, uint chestId) =>
            item.ChestObjectId is not (0 or 0xE0000000) && item.ItemId != 0 && item.ChestObjectId == chestId;

        private static uint BaseItemId(uint itemId) => itemId >= 1_000_000 ? itemId - 1_000_000 : itemId; // high quality items are id + 1000000

        private static bool HasItemsFrom(Loot* loot, uint chestId)
        {
            Span<LootItem> items = loot->Items;
            for (int i = 0; i < items.Length; i++)
                if (IsFromChest(items[i], chestId))
                    return true;
            return false;
        }

        // 1. open the chest, or (if someone else opened it) touch it, until its items are in the loot list
        internal static bool OpenChest(IGameObject chest)
        {
            Loot* loot = Loot.Instance();
            if (loot != null && HasItemsFrom(loot, chest.EntityId))
                return true;

            if (EzThrottler.Throttle("SplitLoot-Open", RetryIntervalMs))
            {
                if (ObjectHelper.GetDistanceToPlayer(chest) > 2f)
                    MovementHelper.Move(chest, 0.25f, 2f);
                else
                    ObjectHelper.InteractWithObject(chest);
            }
            return false;
        }

        // our position in the party: number of party members with a lower entity id (0 when not in a party)
        private static int MyRank()
        {
            uint me = Player.Object?.EntityId ?? 0;
            int rank = 0;
            foreach (Dalamud.Game.ClientState.Party.IPartyMember member in Svc.Party)
                if (member.EntityId != 0 && member.EntityId < me)
                    rank++;
            return rank;
        }

        // position of item i among the chest's copies of the same item, ordered by index in the chest (shared by every client)
        private static int CopyIndex(Span<LootItem> items, int i, uint chestId)
        {
            uint baseId = BaseItemId(items[i].ItemId);
            int position = 0;
            for (int j = 0; j < items.Length; j++)
                if (j != i && IsFromChest(items[j], chestId) && BaseItemId(items[j].ItemId) == baseId && items[j].ChestItemIndex < items[i].ChestItemIndex)
                    position++;
            return position;
        }

        // 2. roll on every item of the chest we haven't rolled on yet; done when none is left
        internal static bool RollChest(uint chestId)
        {
            Loot* loot = Loot.Instance();
            if (loot == null)
                return false;
            if (!TryGetRollItem(out RollItemDelegate? roll))
                return true;

            int rank = MyRank();
            Span<LootItem> items = loot->Items;
            bool done = true;
            for (int i = 0; i < items.Length; i++)
            {
                LootItem item = items[i];
                if (!IsFromChest(item, chestId) || item.RollResult != RollResult.UnAwarded || item.RollState is RollState.Rolled or RollState.Unavailable or RollState.Unknown)
                    continue;

                done = false;
                RollResult option = CopyIndex(items, i, chestId) != rank ? RollResult.Passed : item.RollState switch
                {
                    RollState.UpToNeed  => RollResult.Needed,
                    RollState.UpToGreed => RollResult.Greeded, // can't Need it (e.g. a unique item we already have)
                    _                   => RollResult.Passed
                };
                if (EzThrottler.Throttle($"SplitLoot-Roll-{i}", RetryIntervalMs))
                {
                    ADLogging.Info($"SplitLoot: item {item.ItemId} (chest index {item.ChestItemIndex}), our rank {rank} -> {option}");
                    roll!(loot, option, (uint)i);
                }
            }
            return done;
        }

        // 3. wait until every item of the chest has been handed out (the loot timer ends it even if someone never rolls)
        internal static bool IsDistributed(uint chestId)
        {
            Loot* loot = Loot.Instance();
            if (loot == null)
                return true;
            Span<LootItem> items = loot->Items;
            for (int i = 0; i < items.Length; i++)
                if (IsFromChest(items[i], chestId) && items[i].RollResult != RollResult.Awarded)
                    return false;
            return true;
        }
    }
}
