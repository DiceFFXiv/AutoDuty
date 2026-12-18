using AutoDuty.Helpers;
using ECommons;
using ECommons.Automation.NeoTaskManager;
using ECommons.DalamudServices;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using AutoDuty.Logging;

namespace AutoDuty.Managers
{
    using ECommons.UIHelpers.AddonMasterImplementations;
    using static Data.Classes;
    using Action = System.Action;

    public class VariantManager(TaskManager _taskManager)
    {
        internal unsafe void RegisterVariantDuty(Content content)
        {
            if (content.TerritoryType == AdvancedMerchantsTaleTerritory)
            {
                this.RegisterAdvancedMerchantsTale(content);
                return;
            }

            if (content.VVDIndex < 0)
                return;
            _taskManager.Enqueue(() => ADLogging.Info($"Queueing Duty: {content.Name}"),   "RegisterVariantDuty");
            _taskManager.Enqueue(() => ADLogging.Info($"Index#: {content.VVDIndex}"),      "RegisterVariantDuty");
            _taskManager.Enqueue(() => Plugin.action = $"Queueing Duty: {content.Name}", "RegisterVariantDuty");
            AtkUnitBase* addon = null;
            AtkUnitBase* yesno = null;

            if (!PlayerHelper.IsValid)
            {
                _taskManager.Enqueue(() => PlayerHelper.IsValid, "RegisterVariantDuty", new TaskManagerConfiguration(int.MaxValue));
                _taskManager.EnqueueDelay(2000);
            }
            _taskManager.Enqueue(() => Plugin.VariantPath = 0);
            _taskManager.Enqueue((Action)(() => GenericHelpers.TryGetAddonByName("VVDFinder", out addon)), "RegisterVariantDuty");
            _taskManager.Enqueue(() =>
                                 {
                                     if (addon == null) OpenVVD();
                                 }, "RegisterVariantDuty");
            _taskManager.Enqueue(() => GenericHelpers.TryGetAddonByName("VVDFinder", out addon) && GenericHelpers.IsAddonReady(addon), "RegisterVariantDuty");
            _taskManager.Enqueue(() => AddonHelper.FireCallBack(addon, true, 13, content.VVDIndex + 1),                                "RegisterVariantDuty");
            _taskManager.EnqueueDelay(500);
            _taskManager.Enqueue(() => AddonHelper.FireCallBack(addon, true, 12, 1), "RegisterVariantDuty");
            _taskManager.EnqueueDelay(500);
            _taskManager.Enqueue(() => AddonHelper.FireCallBack(addon, true, 4, 0), "RegisterVariantDuty");
            _taskManager.EnqueueDelay(500);
            _taskManager.Enqueue(() => GenericHelpers.TryGetAddonByName("SelectYesno", out yesno) && GenericHelpers.IsAddonReady(yesno),           "RegisterVariantDuty");
            _taskManager.Enqueue(() => AddonHelper.FireCallBack(yesno, true, 0, 1),                                                                "RegisterVariantDuty");
            _taskManager.Enqueue(() => GenericHelpers.TryGetAddonByName("ContentsFinderConfirm", out addon) && GenericHelpers.IsAddonReady(addon), "RegisterVariantDuty");
            _taskManager.Enqueue(() => AddonHelper.FireCallBack(addon, true, 8),                                                                   "RegisterVariantDuty");
        }

        private static unsafe void OpenVVD() =>
            AgentModule.Instance()->GetAgentByInternalId(AgentId.VVDFinder)->Show();

        // The Merchant's Tale (Advanced) is queued from the "Extra" tab of the same window, which works differently from the variant tab:
        // the tab button toggles between the two tabs, the matching checkbox is remembered per tab, and joining asks for no Yes/No.
        // Window values and callbacks below were read with /ad dumpaddon and /ad callbacklog (logs of 2026-12-13/14).
        internal const uint AdvancedMerchantsTaleTerritory  = 1316;
        private const uint AdvancedMerchantsTaleSelectionId = 112646; // value[128] while the Advanced Merchant's Tale is selected
        private const int  ValueTab                         = 3;      // 0 = variant tab, 1 = extra tab
        private const int  ValueExtraMatching               = 8;      // extra tab's "use matching when the party has fewer than 4" checkbox
        private const int  ValueSelectedDuty                = 128;

        // The window answered each callback within the same frame in the logs (tab switch -> new selection 7 ms later),
        // so waiting a full second before sending a callback again can't send a toggle twice before the window has updated.
        private const int ResendIntervalMs = 1000;

        private unsafe delegate bool WindowStateCheck(AtkUnitBase* addon);

        private static unsafe bool TryGetVVDFinder(out AtkUnitBase* addon) =>
            GenericHelpers.TryGetAddonByName("VVDFinder", out addon) && GenericHelpers.IsAddonReady(addon) && addon->AtkValuesCount > ValueSelectedDuty;

        private static unsafe bool IsExtraTab(AtkUnitBase* addon)        => addon->AtkValues[ValueTab].UInt == 1;
        private static unsafe bool IsAdvancedSelected(AtkUnitBase* addon) => addon->AtkValues[ValueSelectedDuty].UInt == AdvancedMerchantsTaleSelectionId;
        private static unsafe bool IsMatchingOff(AtkUnitBase* addon)      => !addon->AtkValues[ValueExtraMatching].Bool;

        private static unsafe bool IsReadyToJoin(AtkUnitBase* addon) => IsExtraTab(addon) && IsAdvancedSelected(addon) && IsMatchingOff(addon);

        // sends the callback until the window reports the wanted state, at most once per ResendIntervalMs
        private static unsafe bool EnsureWindowState(string step, WindowStateCheck isDone, params object[] callback)
        {
            if (!TryGetVVDFinder(out AtkUnitBase* addon))
                return false;
            if (isDone(addon))
                return true;
            if (global::ECommons.Throttlers.EzThrottler.Throttle($"AdvancedMerchantsTale-{step}", ResendIntervalMs))
            {
                ADLogging.Debug($"Advanced Merchant's Tale queue: {step}, firing VVDFinder callback {string.Join(", ", callback)}");
                AddonHelper.FireCallBack(addon, true, callback);
            }
            return false;
        }

        private unsafe void RegisterAdvancedMerchantsTale(Content content)
        {
            _taskManager.Enqueue(() => ADLogging.Info($"Queueing Duty: {content.Name}"), "RegisterAdvancedMerchantsTale");
            _taskManager.Enqueue(() => Plugin.action = $"Queueing Duty: {content.Name}", "RegisterAdvancedMerchantsTale");

            if (!PlayerHelper.IsValid)
            {
                _taskManager.Enqueue(() => PlayerHelper.IsValid, "RegisterAdvancedMerchantsTale", new TaskManagerConfiguration(int.MaxValue));
                _taskManager.EnqueueDelay(2000);
            }
            _taskManager.Enqueue(() => Plugin.VariantPath = 0);
            _taskManager.Enqueue(() =>
                                 {
                                     if (!GenericHelpers.TryGetAddonByName("VVDFinder", out AtkUnitBase* _))
                                         OpenVVD();
                                 }, "RegisterAdvancedMerchantsTale-Open");
            _taskManager.Enqueue(() => TryGetVVDFinder(out _), "RegisterAdvancedMerchantsTale-WaitWindow");
            _taskManager.Enqueue(() => EnsureWindowState("ExtraTab", IsExtraTab, 1),                  "RegisterAdvancedMerchantsTale-ExtraTab");
            _taskManager.Enqueue(() => EnsureWindowState("SelectDuty", IsAdvancedSelected, 7, 11, 8), "RegisterAdvancedMerchantsTale-SelectDuty");
            _taskManager.Enqueue(() => EnsureWindowState("MatchingOff", IsMatchingOff, 6, 0),        "RegisterAdvancedMerchantsTale-MatchingOff");
            _taskManager.Enqueue(() =>
                                 {
                                     // a step above that timed out falls through to here: never join with the wrong tab, duty or matching setting
                                     if (!TryGetVVDFinder(out AtkUnitBase* addon) || !IsReadyToJoin(addon))
                                     {
                                         ADLogging.Error("Advanced Merchant's Tale queue: the duty finder is not on the Extra tab with the Advanced Merchant's Tale selected and matching off, stopping");
                                         _taskManager.Abort();
                                         Plugin.Stage = Stage.Stopped;
                                         return;
                                     }
                                     AddonHelper.FireCallBack(addon, true, 12);

                                     // like QueueHelper does for regular duties: tell the multibox clients to accept the duty confirmation
                                     if (global::AutoDuty.Multibox.MultiboxUtility.Config is { MultiBox: true, Host: true })
                                         global::AutoDuty.Multibox.MultiboxUtility.Server.Queue();
                                 }, "RegisterAdvancedMerchantsTale-Join");
            AtkUnitBase* confirm = null;
            _taskManager.Enqueue(() => GenericHelpers.TryGetAddonByName("ContentsFinderConfirm", out confirm) && GenericHelpers.IsAddonReady(confirm), "RegisterAdvancedMerchantsTale-WaitConfirm");
            _taskManager.Enqueue(() => AddonHelper.FireCallBack(confirm, true, 8),                                                                     "RegisterAdvancedMerchantsTale-Confirm");
        }

        public static unsafe bool SelectPath(int option)
        {
            if (!GenericHelpers.TryGetAddonByName("VVDVoteRoute", out AtkUnitBase* addon) || !addon->IsReady)
                return false;

            AddonMaster.VVDVoteRoute voteRoute = new(addon);
            if (option >= voteRoute.EntryCount)
            {
                ADLogging.Error($"Failed to select path, option {option} is out of range. Entry count: {voteRoute.EntryCount}");
                return true;
            }

            if (option == 0)
            {
                Plugin.VariantPath = voteRoute.SelectedEntryNPC switch
                {
                    1 => 1,
                    2 => 10,
                    3 => 6,
                    _ => 1
                };
            }

            voteRoute.Entries[option].Select();
            return true;
        }
    }
}