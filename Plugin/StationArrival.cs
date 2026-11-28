using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Keen.Game2.Simulation.GameSystems.Encounters;
using Keen.Game2.Simulation.GameSystems.Identities;
using Keen.Game2.Simulation.GameSystems.Ownership;
using Keen.Game2.Simulation.GameSystems.Player;
using Keen.Game2.Simulation.StreamedUI.Contracts;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Memory;

namespace VallationFix;

internal static class StationArrival
{
    private static PropertyInfo sharingMode;
    private static Func<long, long, bool> sameFaction;
    private static readonly FieldInfo Storage = AccessTools.Field(typeof(ContractSessionComponent), "_storage");
    private static readonly MethodInfo Sharing = AccessTools.Method(Storage.FieldType, "GetSharingIdentities");
    private delegate Buffer<IdentityId, Inline8<IdentityId>> GetSharing(IdentityId person, ContractId contract, ContractStateChange change);
    [ThreadStatic] private static IdentityId? caller;

    internal static void Install(Harmony harmony)
    {
        const string ns = "Y51_SE2Online.SyncEngine.";
        sharingMode = AccessTools.Property(AccessTools.TypeByName(ns + "HostWorld"), "HostContracts")
            ?? throw new MissingMemberException("Y51 HostContracts");
        var factionMethod = AccessTools.Method(AccessTools.TypeByName(ns + "TeamPermissions"), "SameOnlineFaction",
            new[] { typeof(long), typeof(long) }) ?? throw new MissingMethodException("Y51 SameOnlineFaction");
        sameFaction = factionMethod.CreateDelegate<Func<long, long, bool>>();
        var ctor = AccessTools.Constructor(typeof(ContractsScreenModelServer), new[] {
            typeof(ContractSessionComponent), typeof(ContractBlockComponent), typeof(IPerPlayerData), typeof(IdentityId) });
        if (ctor == null) throw new MissingMethodException("ContractsScreenModelServer");
        Harmony.ReversePatch(AccessTools.Method(typeof(ContractSessionComponent), "FinishContract"),
            new HarmonyMethod(typeof(StationArrival), nameof(FinishOneGroup)),
            AccessTools.Method(typeof(StationArrival), nameof(ScopeFinish)));
        harmony.Patch(ctor, postfix: new HarmonyMethod(typeof(StationArrival), nameof(Opened)));
    }

    private static void Opened(ContractSessionComponent __0, ContractBlockComponent __1, IdentityId __3)
    {
        if (caller.HasValue || __1 == null || __1.Id != ObjectiveFilter.Terminal || !__3.IsValid()) return;
        try { FinishFlight(__0, __1, __3); }
        catch (Exception error) { Console.WriteLine("[Vallation Fix] Cannot confirm arrival: " + error.GetBaseException().Message); }
    }

    private static void FinishFlight(ContractSessionComponent contracts, ContractBlockComponent terminal, IdentityId who)
    {
        var state = contracts.GetContractsStateFor(who);
        if (state == null) return;
        var flights = state.AcceptedContracts.Where(id => contracts.TryGetContractData(id)?.Definition?.Guid == ObjectiveFilter.Flight).Take(2).ToArray();
        if (flights.Length != 1) return;
        var session = terminal.GetSession();
        var position = terminal.Entity.Data.GetWorldTransform().Position;
        bool present = session.GetEntitiesOfType<CharacterLifeComponent>().Any(e =>
            e.TryGet<CharacterLifeComponent>()?.IsAlive == true && e.TryGet<OwnershipComponent>()?.Owner == who &&
            Vector3D.DistanceSquared(e.Data.GetWorldTransform().Position, position) <= 15 * 15);
        if (!present) return;
        var mode = sharingMode.GetValue(null)?.ToString();
        var id = flights[0];
        caller = who;
        try
        {
            if (mode == "Shared")
                contracts.FinishContract(id);
            else if (mode == "Own" || mode == "Faction")
                FinishForGroup(contracts, session, who, id, mode == "Faction");
        }
        finally { caller = null; }
        if (state.FinishedContracts.Contains(id))
            Console.WriteLine("[Vallation Fix] Arrival confirmed. Flight ready to claim.");
    }

    private static void FinishForGroup(ContractSessionComponent contracts, Session session, IdentityId who, ContractId id, bool faction)
    {
        var people = session.SessionComponents.Get<IdentitiesSessionComponent>().GetPlayerIdentityIds().ToArray();
        var getSharing = Sharing.CreateDelegate<GetSharing>(Storage.GetValue(contracts));
        using var sharing = getSharing(who, id, ContractStateChange.Finished);
        var recipients = sharing.Data.ToArray().ToHashSet();
        if (!recipients.Contains(who) || !recipients.IsSubsetOf(people) ||
            recipients.Any(p => p != who && (!faction || !sameFaction((long)p, (long)who)))) return;
        bool anotherGroupActive = false;
        foreach (var person in people)
        {
            var other = contracts.GetContractsStateFor(person);
            bool participating = recipients.Contains(person);
            if (!participating)
            {
                anotherGroupActive |= other.AcceptedContracts.Contains(id);
                continue;
            }
            if (!other.AcceptedContracts.Contains(id)) return;
            if (other.FinishedContracts.Contains(id) || other.CompletedContracts.Contains(id) ||
                other.FailedContracts.Any(f => f.Contract == id)) return;
            using var group = getSharing(person, id, ContractStateChange.Finished);
            if (!recipients.SetEquals(group.Data.ToArray())) return;
        }
        if (anotherGroupActive) FinishOneGroup(contracts, id);
        else contracts.FinishContract(id);
    }

    // Only the private copy below receives this rewrite. The engine's public FinishContract
    // still runs normally for other quests. Reuse the native storage transitions and signals,
    // while leaving the shared encounter alive for other groups that are still travelling.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void FinishOneGroup(ContractSessionComponent contracts, ContractId id) =>
        throw new InvalidOperationException("Scoped flight completion hook unavailable.");

    private static IEnumerable<IdentityId> OnlyCaller(IdentitiesSessionComponent identities) =>
        new[] { caller ?? throw new InvalidOperationException("Missing arrival identity.") };
    private static void KeepEncounter(ContractSessionComponent contracts, ContractId id) { }

    private static IEnumerable<CodeInstruction> ScopeFinish(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        void Replace(MethodInfo original, string name)
        {
            var instruction = code.Single(i => i.Calls(original));
            instruction.opcode = OpCodes.Call;
            instruction.operand = AccessTools.Method(typeof(StationArrival), name);
        }
        Replace(AccessTools.Method(typeof(IdentitiesSessionComponent), "GetPlayerIdentityIds"), nameof(OnlyCaller));
        Replace(AccessTools.Method(typeof(ContractSessionComponent), "AllowDespawn"), nameof(KeepEncounter));
        return code;
    }
}
