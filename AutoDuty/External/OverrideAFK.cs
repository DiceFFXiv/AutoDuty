// Keeps the game from flagging the player as inactive while AutoDuty is navigating.
// Writing zeros to the inactivity timers (the original approach, from https://github.com/awgil/ffxiv_visland/blob/master/OverrideAFK.cs)
// did not stop the in-duty inactivity warning, so this does what AntiAfkKick-Dalamud (NightmareXIV, the plugin AutoDuty's info tab recommends)
// does: once a timer passes 30 s, send a real Left Ctrl key press to the game window, released 200 ms later. The timers themselves are only read.

using AutoDuty.Helpers;
using ECommons.Automation;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;

namespace AutoDuty.External;

internal unsafe class OverrideAFK
{
    private const float TimerLimitSeconds = 30f; // AntiAfkKick's TimerLimit default
    private const int   KeyHoldMs         = 200; // AntiAfkKick's delay between key down and key up
    private const int   LeftControlKey    = 0xA2; // VK_LCONTROL, the key AntiAfkKick sends

    private bool keyHeld;

    public void KeepAlive()
    {
        if (this.keyHeld)
            return;

        InputTimerModule* module = InputTimerModule.Instance();
        if (module == null)
            return;

        float elapsed = System.Math.Max(module->AfkTimer, System.Math.Max(module->ContentInputTimer, module->InputTimer));
        if (elapsed <= TimerLimitSeconds)
            return;

        if (!WindowsKeypress.SendKeyHold(LeftControlKey, null))
            return;

        // released by the scheduler, which runs every frame whatever AutoDuty's stage is, so the key can't stay held if navigation stops meanwhile
        this.keyHeld = true;
        SchedulerHelper.ScheduleAction("OverrideAFK-ReleaseKey", () =>
                                                                {
                                                                    WindowsKeypress.SendKeyRelease(LeftControlKey, null);
                                                                    this.keyHeld = false;
                                                                }, KeyHoldMs);
    }
}
