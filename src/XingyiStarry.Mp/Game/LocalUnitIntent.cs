using System;
using System.Collections.Generic;
using ANNW;
using HarmonyLib;
using XingyiStarry.Mp.Session;

namespace XingyiStarry.Mp.Game;

// Native selection owns reversible same-cell setup. Only its action flags must
// be hidden from authority; movement goals remain local planner input.
internal static class LocalUnitIntent
{
    private readonly struct Flags
    {
        internal readonly bool Moved, Actioned, SamePosition;
        internal Flags(UnitData unit) { Moved = unit.moved; Actioned = unit.actioned; SamePosition = unit.moved_to_same_pos; }
        internal void Apply(UnitData unit) { unit.moved = Moved; unit.actioned = Actioned; unit.moved_to_same_pos = SamePosition; }
    }
    private static readonly Dictionary<UnitData, Flags> setups = new Dictionary<UnitData, Flags>();

    internal static void Remember(UnitData unit, Inctor2 target, bool resetAction)
    {
        if (!InputGate.MultiplayerActive || ExecutionContext.IsAuthoritativeExecution || resetAction ||
            target != unit.pos || unit.moved || !LocalCommandUnits.Owned(unit)) return;
        if (!setups.ContainsKey(unit)) setups.Add(unit, new Flags(unit));
    }

    internal static void SelectionCleared()
    {
        foreach (var unit in new List<UnitData>(setups.Keys))
            if (!unit.moved_to_same_pos || unit.dead) setups.Remove(unit);
    }

    internal static IDisposable CanonicalFlags() => new FlagScope();
    private sealed class FlagScope : IDisposable
    {
        private readonly Dictionary<UnitData, Flags> local = new Dictionary<UnitData, Flags>();
        internal FlagScope()
        {
            foreach (var pair in setups) { local.Add(pair.Key, new Flags(pair.Key)); pair.Value.Apply(pair.Key); }
        }
        public void Dispose() { foreach (var pair in local) pair.Value.Apply(pair.Key); }
    }

    internal static void BeginAuthority()
    {
        var players = new HashSet<Player>();
        foreach (var pair in setups)
        {
            pair.Value.Apply(pair.Key);
            pair.Key.Event_ReDraw?.Invoke(false);
            players.Add(pair.Key.player);
        }
        setups.Clear();
        foreach (var player in players) AccessTools.Method(typeof(Player), "UpdateUnactionedUnitCount").Invoke(player, null);
    }
    internal static void Reset() => setups.Clear();

    internal static void ApplySnapshotDefaults(GS_Battle battle)
    {
        foreach (var unit in battle.all_unit.units_alive)
        {
            if (unit.player?.is_ai == false && !unit.sleeping && !unit.skipping)
                unit.ApplyFactoryDefaultAIMode();
        }
    }

    internal static void WriteCanonical(UnitData unit, DynOb save)
    {
        if (unit.player?.is_ai != true)
        {
            save.dic_values.Remove("move_goal");
            save.dic_values.Remove("assist_target_id");
            save.dic_values.Remove("assist_target_type");
            if (!unit.sleeping && !unit.skipping) save.dic_values.Remove("ai_mode");
        }
        if (!setups.TryGetValue(unit, out var state)) return;
        save.SetKey("moved", state.Moved);
        save.SetKey("actioned", state.Actioned);
        save.SetKey("moved_to_same_pos", state.SamePosition);
    }
}

[HarmonyPatch(typeof(UnitData), nameof(UnitData.DoMoveWithAni))]
internal static class LocalSetupCapturePatch
{
    private static void Prefix(UnitData __instance, Inctor2 move_target, bool reset_action) =>
        LocalUnitIntent.Remember(__instance, move_target, reset_action);
}

[HarmonyPatch(typeof(UnitData), nameof(UnitData.DoMove))]
internal static class LocalSetupMoveCapturePatch
{
    private static void Prefix(UnitData __instance, Inctor2 move_target, bool reset_action) =>
        LocalUnitIntent.Remember(__instance, move_target, reset_action);
}

[HarmonyPatch(typeof(UX_Manager), nameof(UX_Manager.ClearUnitSelection))]
internal static class LocalSetupClearPatch
{
    private static void Postfix() { if (InputGate.MultiplayerActive) LocalUnitIntent.SelectionCleared(); }
}

[HarmonyPatch(typeof(UnitData), nameof(UnitData.SaveOb))]
internal static class LocalIntentSavePatch
{
    private static void Postfix(UnitData __instance, DynOb __result)
    {
        if (InputGate.MultiplayerActive || GameStateSerializer.CapturingSnapshot) LocalUnitIntent.WriteCanonical(__instance, __result);
    }
}

// Undo records carry their own AI snapshot in 1.0.13. Keep the native local
// record intact but apply the same projection as UnitData.SaveOb on the wire.
[HarmonyPatch(typeof(UndoableMoveInfo), nameof(UndoableMoveInfo.SaveOb))]
internal static class LocalUndoIntentSavePatch
{
    private static void Postfix(UndoableMoveInfo __instance, DynOb __result)
    {
        if (!InputGate.MultiplayerActive && !GameStateSerializer.CapturingSnapshot) return;
        if (!__instance.has_ai_snapshot || __instance.unit?.player?.is_ai == true) return;
        __result.dic_values.Remove("move_goal");
        __result.dic_values.Remove("has_move_goal");
        if (__instance.saved_ai_mode != UnitAIMode.SLEEP && __instance.saved_ai_mode != UnitAIMode.IDLE)
            __result.dic_values.Remove("ai_mode");
    }
}
