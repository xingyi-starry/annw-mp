using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using XingyiStarry.Mp.Protocol;

namespace XingyiStarry.Mp.Game;

internal static class UnitModeCapture
{
    internal static void Submit(List<UnitData> units, UnitAIMode mode, Action? completed = null)
    {
        if (units.Count == 0) { XingyiStarryMpPlugin.Instance?.NotifyNoEligibleUnits(); return; }
        XingyiStarryMpPlugin.Instance?.SubmitCommand(new GameCommand
        {
            Kind = mode == UnitAIMode.SLEEP ? CommandKind.ToggleSleep : CommandKind.ToggleStandby,
            UnitIds = units.Select(unit => (long)unit.unit_id).ToArray(),
            DesiredToggleState = mode != UnitAIMode.OFF
        }, completed);
    }

    // Waking a unit affects the turn and metal production. Apply the local
    // planner instruction only after the wake has committed on both peers.
    internal static void Plan(List<UnitData> units, Action<UnitData> apply)
    {
        var sleeping = units.FindAll(unit => unit.sleeping || unit.skipping);
        if (sleeping.Count == 0)
        {
            units.ForEach(apply);
            return;
        }
        Submit(sleeping, UnitAIMode.OFF, () => units.FindAll(LocalCommandUnits.Owned).ForEach(apply));
    }
}

[HarmonyPatch(typeof(UI_UnitCmdList), "OnAssistCmdClicked")]
internal static class AssistCommandCapturePatch
{
    private static bool Prefix(SD_UNIT_CMD cmd)
    {
        if (InputGate.ShouldRunOriginal) return true;
        if (!InputGate.MaySubmit) return false;
        if (cmd.Param == "EXECUTE_DECISION") return true;
        var units = LocalCommandUnits.Filter(GS_Battle.self.sel_group_units);
        switch (cmd.Param)
        {
            case "SET_SLEEP":
            case "SET_IDLE":
                UnitModeCapture.Submit(units, cmd.Param == "SET_SLEEP" ? UnitAIMode.SLEEP : UnitAIMode.IDLE);
                break;
            case "AUTO_CONVERT":
                units.RemoveAll(unit => unit.wp_metalmaker is null);
                goto case "CANCEL_ASSIST";
            case "CANCEL_ASSIST":
            case "HOLD":
            case "FREE":
                var mode = cmd.Param == "HOLD" ? UnitAIMode.HOLD : cmd.Param == "FREE" ? UnitAIMode.FREE : UnitAIMode.OFF;
                UnitModeCapture.Plan(units, unit => unit.SetAIMode(mode));
                break;
            default:
                return true;
        }
        return false;
    }
}

[HarmonyPatch(typeof(UX_Manager), "TryExecuteCmdAt")]
internal static class TargetedAssistCapturePatch
{
    private static bool Prefix(SD_UNIT_CMD cmd, GameTileData lt, ref bool __result)
    {
        if (InputGate.ShouldRunOriginal || cmd?.Type != "ASSIST" || lt is null) return true;
        if (!InputGate.MaySubmit) return false;
        if (cmd.Param != "ASSIST_MOVE" && cmd.Param != "ATTACK_MOVE") return true;
        var data = GS_Battle.self;
        var units = LocalCommandUnits.Filter(data.sel_group_units.Count > 0 ? data.sel_group_units : data.selected_units);
        if (!units.Exists(unit => unit.sleeping || unit.skipping)) return true;
        units.RemoveAll(unit => unit.building || unit.template?.chassis is null || unit.template.chassis.is_bd);
        if (units.Count == 0) return false;
        var mode = cmd.Param == "ASSIST_MOVE" ? UnitAIMode.ASSIST_MOVE : UnitAIMode.ATTACK_MOVE;
        var target = lt.GetUnit();
        UnitModeCapture.Plan(units, unit =>
        {
            if (mode == UnitAIMode.ASSIST_MOVE && unit.IsAssistMoveUnit() && target is not null &&
                unit.CanAssistTarget(target, out var type) && unit.SetAssistTarget(target, type)) return;
            unit.SetMoveGoal(lt.pos, mode);
        });
        __result = true;
        return false;
    }
}
