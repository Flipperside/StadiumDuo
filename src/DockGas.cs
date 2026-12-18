using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection.Emit;
using FireUpTheStadium.Drones;
using FireUpTheStadium.Pipes;
using HarmonyLib;

namespace StadiumDuo
{
    // Extend the game's source search so refuelling, placement and the HUD agree.
    [HarmonyPatch(typeof(PipeNetwork), nameof(PipeNetwork.SourceOf))]
    internal static class DockGas
    {
        static readonly Action<PipeRun> Visit = (Action<PipeRun>)Delegate.CreateDelegate(
            typeof(Action<PipeRun>), AccessTools.Method(typeof(PipeNetwork), "Visit"));
        static readonly List<PipeConnector> Ports = new List<PipeConnector>(2);

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var dequeue = AccessTools.Method(typeof(Queue<PipeRun>), nameof(Queue<PipeRun>.Dequeue));
            int matches = 0;
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (!instruction.Calls(dequeue)) continue;
                matches++;
                yield return new CodeInstruction(OpCodes.Dup);
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(DockGas), nameof(VisitDocks)));
            }
            if (matches != 1) throw new InvalidOperationException("Unexpected PipeNetwork.SourceOf traversal");
        }

        static void VisitDocks(PipeRun run)
        {
            // A direct source already ends this search.
            if ((run.StartConnector && run.StartConnector.Kind == PipeConnectorKind.Source) ||
                (run.EndConnector && run.EndConnector.Kind == PipeConnectorKind.Source)) return;
            VisitOtherPort(run.StartConnector);
            VisitOtherPort(run.EndConnector);
        }

        static void VisitOtherPort(PipeConnector inlet)
        {
            if (!inlet || inlet.Kind != PipeConnectorKind.Consumer || !inlet.isActiveAndEnabled) return;
            var root = inlet.Owner;
            if (!root || !root.TryGetComponent<DroneDock>(out var dock) || !dock.isActiveAndEnabled) return;

            // SourceOf is synchronous on the main thread. Reuse scratch space, never cache links.
            dock.GetComponentsInChildren(false, Ports);
            foreach (var port in Ports)
            {
                if (!port || port == inlet || port.Kind != PipeConnectorKind.Consumer ||
                    !port.isActiveAndEnabled || port.Owner != root) continue;
                var next = port.Run;
                if (next && next.isActiveAndEnabled && (next.StartConnector == port || next.EndConnector == port))
                    Visit(next); // The game's visited set also breaks cycles across docks and tees.
            }
            Ports.Clear();
        }
    }

    public sealed partial class Duo
    {
        // Park() disables the brain and removes it from DroneBrain.All. The host still
        // buys gas for it. Running the guest's unpaid purchase would show "No money".
        [HarmonyPatch(typeof(DroneFuel), nameof(DroneFuel.Refuel))]
        static class HostRefuel
        {
            static bool Prefix(DroneFuel __instance, ref bool __result)
            {
                if (!Visiting) return true;
                __result = __instance.IsFull;
                return false;
            }
        }

        static readonly Action<DroneFuel, bool> SetNoMoney = FuelSetter(nameof(DroneFuel.NoMoney));
        static readonly Action<DroneFuel, bool> SetRefueling = FuelSetter(nameof(DroneFuel.Refueling));
        static Action<DroneFuel, bool> FuelSetter(string name) =>
            (Action<DroneFuel, bool>)Delegate.CreateDelegate(typeof(Action<DroneFuel, bool>),
                AccessTools.PropertySetter(typeof(DroneFuel), name));

        // Send a bounded slice per machine update, even for unusually large layouts.
        const int DocksPerUpdate = 180;
        int dockOffset;
        void WriteDockFuel(BinaryWriter w)
        {
            var docks = DroneDock.All;
            if (dockOffset >= docks.Count) dockOffset = 0;
            int count = Math.Min(DocksPerUpdate, docks.Count - dockOffset);
            w.Write(dockOffset);
            w.Write((byte)count);
            for (int i = dockOffset; i < dockOffset + count; i++)
            {
                var dock = docks[i];
                var tank = dock && dock.Docked ? dock.Docked.Fuel : null;
                if (!tank) { w.Write((byte)0); continue; }
                w.Write((byte)(1 | (tank.NoMoney ? 2 : 0) | (tank.Refueling ? 4 : 0)));
                w.Vec(dock.transform.position);
                w.Write(tank.Liters);
            }
        }

        static void ReadDockFuel(BinaryReader r)
        {
            var docks = DroneDock.All;
            int offset = r.ReadInt32(), count = r.ReadByte();
            if (offset < 0 || offset > int.MaxValue - count || count > DocksPerUpdate)
                throw new InvalidDataException("Dock range");
            for (int i = offset; i < offset + count; i++)
            {
                byte flags = r.ReadByte();
                if (flags == 0) continue;
                var pos = r.Vec();
                float liters = r.Number(10000000);
                // A delayed packet can arrive while a different layout is being restored.
                if (i >= docks.Count || !docks[i] || (docks[i].transform.position - pos).sqrMagnitude > .0001f) continue;
                var drone = docks[i].Docked;
                if (!drone || !drone.Fuel) continue;
                drone.Fuel.SetLiters(liters);
                SetNoMoney(drone.Fuel, (flags & 2) != 0);
                SetRefueling(drone.Fuel, (flags & 4) != 0);
            }
        }
    }
}
