using ANNW;
using HarmonyLib;

namespace XingyiStarry.Mp.Game;

[HarmonyPatch(typeof(ANNW_Keyboard_Input), "Update")]
internal static class KeyboardInputScopePatch
{
    internal static bool Active { get; private set; }
    private static void Prefix() => Active = true;
    private static void Finalizer() => Active = false;
}

[HarmonyPatch(typeof(FUI_WorldCursor), "ConfirmAtCursor")]
internal static class KeyboardCursorConfirmPatch
{
    private static bool Prefix() => !InputGate.MultiplayerActive || InputGate.MaySubmit;
}

[HarmonyPatch(typeof(FUI_WorldCursor), "CancelAtCursor")]
internal static class KeyboardCursorCancelPatch
{
    private static bool Prefix() => !InputGate.MultiplayerActive || InputGate.MaySubmit;
}

[HarmonyPatch(typeof(InputKeybinding), nameof(InputKeybinding.IsActionKeyPressed))]
internal static class KeyBindingCommandCapturePatch
{
    private static void Postfix(InputAction action, ref bool __result)
    {
        if (!__result || !InputGate.MultiplayerActive) return;
        if (InputGate.TextInputCaptured) { __result = false; return; }
        if (!KeyboardInputScopePatch.Active) return;
        if (action == InputAction.SelfDestroy)
        {
            if (!InputGate.MaySubmit) __result = false;
            return;
        }
        if (action == InputAction.SetUnitToStay)
        {
            if (!InputGate.MaySubmit) __result = false;
            return; // Native ProcUnitsStay and native selection undo are local.
        }
        if (action != InputAction.StandByAndNext && action != InputAction.ToggleStandby &&
            action != InputAction.ToggleSleep) return;

        __result = false;
        if (!InputGate.MaySubmit) return;
        var units = LocalCommandUnits.Filter(GS_Battle.self.selected_units);
        UnitModeCapture.Submit(units, action == InputAction.ToggleSleep ? UnitAIMode.SLEEP : UnitAIMode.IDLE,
            action == InputAction.StandByAndNext ? new System.Action(SelectNextUnit) : null);
    }

    private static void SelectNextUnit() =>
        AccessTools.Method(typeof(GameAPI), "SelectNextUnit").Invoke(GameAPI.self, null);
}

[HarmonyPatch(typeof(InputKeybinding), nameof(InputKeybinding.IsActionKeyHeld))]
internal static class HeldKeyBindingUiCapturePatch
{
    private static void Postfix(ref bool __result)
    {
        if (__result && InputGate.MultiplayerActive && InputGate.TextInputCaptured) __result = false;
    }
}

[HarmonyPatch(typeof(CameraInput), "UpdateCameraZoom")]
internal static class CameraZoomUiCapturePatch
{
    private static bool Prefix() => !InputGate.MultiplayerActive || !InputGate.PointerOverChat;
}
