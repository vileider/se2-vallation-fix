using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Keen.Game2.Simulation.GameSystems.Encounters;
using Keen.Game2.Simulation.GameSystems.Identities;
using Keen.Game2.Simulation.GameSystems.Missions.Objectives.Core;
using Keen.Game2.Simulation.GameSystems.Ownership;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.DCS.Components;
using Keen.VRage.Multiplayer;

namespace VallationFix;

internal static class ObjectiveFilter
{
    internal static readonly Guid Terminal = new("cdcad8a8-657f-4df5-9a7b-5fad42a446a1");
    internal static readonly Guid Flight = new("0995fa53-5d31-45b2-924f-c6b407565866");
    private static readonly AccessTools.FieldRef<IdentitiesSessionComponent, Dictionary<ClientId, IdentityId>> Identities =
        AccessTools.FieldRefAccess<IdentitiesSessionComponent, Dictionary<ClientId, IdentityId>>("_clientIds");
    private static readonly AccessTools.FieldRef<ContractSessionComponent, Dictionary<ContractId, Guid>> Providers =
        AccessTools.FieldRefAccess<ContractSessionComponent, Dictionary<ContractId, Guid>>("_contractToBlock");
    private static bool reportedError;

    internal static void CheckBindings()
    {
        if (Identities == null || Providers == null) throw new MissingFieldException("Contract or identity map");
    }

    internal static bool IsArrival(MissionObjective item) =>
        item != null && item.State == MissionObjectiveState.Active &&
        (string)item.Title.TextId == "FTUEObj7aTitle" && (string)item.Description.TextId == "FTUEObj7aDesc";

    internal static List<MissionObjective> ForPlayer(List<MissionObjective> reply, ReplicationEventContext request)
    {
        if (reply == null || !reply.Exists(IsArrival)) return reply;
        try
        {
            var components = request.Session?.SessionComponents;
            var identities = components?.TryGet<IdentitiesSessionComponent>();
            var contracts = components?.TryGet<ContractSessionComponent>();
            if (identities == null || contracts == null ||
                !Identities(identities).TryGetValue(request.ClientId, out var who) || !who.IsValid()) return reply;
            var state = contracts.GetContractsStateFor(who);
            if (state == null) return reply;
            var providers = Providers(contracts);
            bool FromStation(ContractId id) => providers.TryGetValue(id, out var provider) && provider == Terminal;
            bool IsFlight(ContractId id) => contracts.TryGetContractData(id)?.Definition?.Guid == Flight;
            if (ArrivalProven(state.AcceptedContracts, state.FinishedContracts, state.CompletedContracts, FromStation, IsFlight))
                reply.RemoveAll(IsArrival);
        }
        catch (Exception error)
        {
            if (!reportedError)
            {
                reportedError = true;
                Console.WriteLine("[Vallation Fix] Could not verify player progress: " + error.GetBaseException().Message);
            }
        }
        return reply;
    }

    internal static bool ArrivalProven(IEnumerable<ContractId> accepted, IEnumerable<ContractId> finished,
        IEnumerable<ContractId> completed, Func<ContractId, bool> fromStation, Func<ContractId, bool> isFlight) =>
        accepted.Any(fromStation) || finished.Any(id => fromStation(id) || isFlight(id))
                                  || completed.Any(id => fromStation(id) || isFlight(id));
}
