using System;
using System.Collections.Generic;
using System.IO;
using FireUpTheStadium.Drones;
using FireUpTheStadium.Pipes;
using HarmonyLib;
using UnityEngine;

namespace StadiumDuo
{
    // Extend the game's source search so refuelling, placement and the HUD agree.
    [HarmonyPatch(typeof(PipeNetwork), nameof(PipeNetwork.SourceOf),new[]{typeof(PipeRun)})]
    internal static class DockGas
    {
        // Only supplement an unsuccessful native search. No dependency on private
        // game queues, helper names or the IL emitted for the traversal.
        // Resolve role names at startup in case a build renumbers the enum.
        static PipeConnectorKind Role(string name) =>
            (PipeConnectorKind)Enum.Parse(typeof(PipeConnectorKind), name);
        static readonly PipeConnectorKind Source = Role("Source");
        static readonly PipeConnectorKind Tee = Role("Tee");
        static readonly PipeConnectorKind Consumer = Role("Consumer");
        static readonly Queue<PipeRun> Pending = new Queue<PipeRun>();
        static readonly HashSet<PipeRun> Seen = new HashSet<PipeRun>();

        static void Postfix(PipeRun __0, ref PipeConnector __result)
        {
            if (__result || !__0 || !__0.isActiveAndEnabled) return;
            try
            {
                Enqueue(__0);
                while (Pending.Count != 0)
                {
                    var run = Pending.Dequeue();
                    var a = run.StartConnector;
                    var b = run.EndConnector;
                    if (IsSource(a)) { __result = a; return; }
                    if (IsSource(b)) { __result = b; return; }
                    var first = Follow(a);
                    var second = Follow(b);
                    var ports = PipeConnector.All;
                    for (int i = 0; i < ports.Count; i++)
                    {
                        var port = ports[i];
                        if (!port || !port.isActiveAndEnabled) continue;
                        if (port.Kind == Tee && port.Host == run)
                            Enqueue(port.Run);
                        else if ((first || second) && port.Kind == Consumer &&
                            ((first && first == port.Owner) || (second && second == port.Owner)))
                        {
                            var next = port.Run;
                            if (next && (next.StartConnector == port || next.EndConnector == port))
                                Enqueue(next);
                        }
                    }
                }
            }
            finally { Pending.Clear(); Seen.Clear(); }
        }

        static bool IsSource(PipeConnector port) =>
            port && port.isActiveAndEnabled && port.Kind == Source;

        static void Enqueue(PipeRun run)
        {
            if (run && run.isActiveAndEnabled && Seen.Add(run)) Pending.Enqueue(run);
        }

        static Transform Follow(PipeConnector port)
        {
            if (!port || !port.isActiveAndEnabled) return null;
            if (port.Kind == Tee) Enqueue(port.Host);
            if (port.Kind != Consumer) return null;
            var root = port.Owner;
            return root && root.TryGetComponent<DroneDock>(out var dock) && dock.isActiveAndEnabled ? root : null;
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

        static Action<DroneFuel, bool> SetNoMoney;
        static Action<DroneFuel, bool> SetRefueling;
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
