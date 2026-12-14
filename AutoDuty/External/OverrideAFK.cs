// Keeps the game's inactivity timers at zero while AutoDuty is navigating.
// Originally from https://github.com/awgil/ffxiv_visland/blob/master/OverrideAFK.cs, which read the module from UIModule vtable slot 55;
// a game update moved it to slot 56 (slot 55 is now GetGroupPoseStampModule), so the old code reset nothing and wrote into another module.
// FFXIVClientStructs now maps this module as InputTimerModule and keeps its vtable slot up to date with each game patch.

using FFXIVClientStructs.FFXIV.Client.UI.Misc;

namespace AutoDuty.External;

internal unsafe class OverrideAFK
{
    public void ResetTimers()
    {
        InputTimerModule* module = InputTimerModule.Instance();
        if (module == null)
            return;

        module->AfkTimer          = 0;
        module->ContentInputTimer = 0;
        module->InputTimer        = 0;
    }
}
