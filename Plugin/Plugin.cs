using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Keen.Game2.Simulation.GameSystems.Missions;
using Keen.Game2.Simulation.GameSystems.Missions.Objectives.Core;
using Keen.VRage.Core.Plugins;
using Keen.VRage.Core.Project;
using Keen.VRage.Multiplayer;
using Keen.VRage.Multiplayer.NetworkStories;

namespace VallationFix;

public sealed class Plugin : IPlugin, IDisposable
{
    private readonly Harmony harmony = new("knt.se2.vallation-arrival");
    private readonly PluginHost host;
    private bool installed;

    public Plugin(PluginHost host)
    {
        this.host = host;
        if (host.Args.Contains("-y51headless", StringComparer.OrdinalIgnoreCase))
            host.OnBeforeProjectsLoaded += Install;
    }

    private void Install(List<VRageProject> projects)
    {
        if (installed) return;
        try
        {
            var story = AccessTools.Method(typeof(MissionSessionComponent), "GetMissionObjectives");
            var machine = story?.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType;
            var move = machine?.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (move == null) throw new MissingMethodException("MissionSessionComponent.GetMissionObjectives / MoveNext");
            ObjectiveFilter.CheckBindings();
            harmony.Patch(move, transpiler: new HarmonyMethod(typeof(Plugin), nameof(FilterReply)));
            StationArrival.Install(harmony);
            installed = true;
            Console.WriteLine("[Vallation Fix] Ready: Vallation terminal and player HUD.");
        }
        catch (Exception error)
        {
            harmony.UnpatchAll(harmony.Id);
            Console.WriteLine("[Vallation Fix] Disabled for this build: " + error.GetBaseException().Message);
        }
    }

    // Filter only the finished copy returned to this request's authenticated player.
    // Keep the original server hop, validation, result builder and exception handling.
    private static IEnumerable<CodeInstruction> FilterReply(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        var code = instructions.ToList();
        var locals = original.GetMethodBody().LocalVariables;
        var getResult = AccessTools.Method(typeof(ServerRequest), "GetResult");
        var send = AccessTools.Method(typeof(NetworkStoryMethodBuilder<List<MissionObjective>>), "SetResult");
        int read = code.FindIndex(i => i.Calls(getResult));
        int write = code.FindIndex(i => i.Calls(send));
        if (read < 0 || write <= read + 1 || code.Count(i => i.Calls(getResult)) != 1 ||
            code.Count(i => i.Calls(send)) != 1)
            throw new InvalidOperationException("Unexpected objective request layout.");
        var store = code[read + 1];
        if (!store.IsStloc() || locals[store.LocalIndex()].LocalType != typeof(ReplicationEventContext))
            throw new InvalidOperationException("Unknown request identity layout.");
        var context = CodeInstruction.LoadLocal(store.LocalIndex()).MoveLabelsFrom(code[write]);
        code.InsertRange(write, new[] { context, CodeInstruction.Call(typeof(ObjectiveFilter), nameof(ObjectiveFilter.ForPlayer)) });
        return code;
    }

    public void Dispose()
    {
        host.OnBeforeProjectsLoaded -= Install;
        if (installed) harmony.UnpatchAll(harmony.Id);
    }
}
