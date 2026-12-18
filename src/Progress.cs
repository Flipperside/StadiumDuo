using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using FireUpTheStadium.Save;
using FireUpTheStadium.Upgrades;
using FireUpTheStadium.Shop;
using FireUpTheStadium.Economy;
using FireUpTheStadium.Interaction;
using FireUpTheStadium.Modules;
using FireUpTheStadium.Vault;
using FireUpTheStadium.Environment;
using FireUpTheStadium.Goals;
using FireUpTheStadium.Tools;

namespace StadiumDuo
{
    public sealed partial class Duo
    {
        [Serializable] sealed class Shared { public string levels,tools,vault,stash,goals; }
#pragma warning disable 0649
        [Serializable] sealed class ToolsState { public List<string> owned; }
        [Serializable] sealed class VaultState
        {
            public int keys;
            public List<Vector3> openDoors;
            public List<string> doorModules,foundModules;
            public string activeModule;
            public List<int> lyingKeys;
        }
        [Serializable] sealed class StashState { public List<int> seats,coins; public int found; public long earnedCents; }
#pragma warning restore 0649
        readonly HashSet<string> pending = new HashSet<string>();
        string sentProgress;
        Shared last;
        float nextProgress,nextBalance,nextGas,refresh;
        double hostTime=-1;
        long sentCents=-1, sentDebt=-1, gasCost;
        void ResetProgress()
        {
            pending.Clear(); last=null; sentProgress=null; nextBalance=nextProgress=nextGas=refresh=0;
            gasCost=0; sentCents=sentDebt=-1; hostTime=-1; botsFilled.Clear(); cartsFilled.Clear();
        }
        void Request(ActionId action,string key,int number=0,long cost=0,Vector3 position=default)
        {
            if ((action==ActionId.Tool || action==ActionId.Upgrade) && !pending.Add(action+"|"+key)) return;
            Send(Op.Command,w=>{w.Write((byte)action);w.Write(key);w.Write(number);w.Write(cost);w.Vec(position);});
        }
        bool CollectLitter(int index)
        {
            if (index<0 || index/8>=db.Count) return false;
            var sp=Find<LitterSpawner>();
            var items=new List<LitterInstance>();
            if (!sp) return false;
            sp.GetSeatLitter(index/8,items);
            foreach (var item in items) if (item.id==index) return sp.Collect(item);
            return false;
        }
        bool Purchase(ActionId a,string key,int n,long cost,Vector3 point)
        {
            switch(a)
            {
                case ActionId.BotFuel: case ActionId.CartFuel: return AcceptFuel(a,n,cost,point);
                case ActionId.Upgrade:
                    foreach (var c in upgrades.Definition.categories)
                    foreach (var node in c.nodes)
                    {
                        if (c.id+"."+node.id!=key || node.placeholder) continue;
                        if (upgrades.Level(c,node)!=n || upgrades.NextPrice(c,node)!=cost) return false;
                        return upgrades.TryBuy(c,node)==UpgradeBuyResult.Bought;
                    }
                    break;
                case ActionId.Tool:
                    var item=shop.Catalog.items.FirstOrDefault(x=>x!=null && x.id==key);
                    if (item==null || shop.StateOf(item)!=ToolShopItemState.Available || shop.PriceOf(item)!=cost) return false;
                    var old=inventory.Current;
                    bool paid=shop.Activate(item)==ToolShopResult.Bought;
                    if(old) inventory.Select(old);
                    return paid;
                case ActionId.Station:
                    var pad=StationPad.All.FirstOrDefault(x=>x && !x.Purchased && (x.transform.position-point).sqrMagnitude<.04f);
                    if (!pad || cost!=pad.PriceCents || !wallet.TrySpend(cost)) return false;
                    if (pad.Build()) { nextStructure=0; return true; }
                    wallet.Add(cost); break;
                case ActionId.Fuel:
                    var debt=GasDebt.Instance;
                    if(cost<=0 || cost>Math.Max(fuel.PricePerLiterCents,1L)*10000) return false;
                    long cash=Math.Min(wallet.Cents,cost);
                    if (cash<cost && (!debt || debt.AvailableCents<cost-cash)) return false;
                    if(cash>0 && !wallet.TrySpend(cash)) return false;
                    if(cash<cost) debt.Borrow(cost-cash);
                    GasPrice.NoteSpend(cost); return true;
                case ActionId.Key:
                    var k=VaultKeyPickup.All.FirstOrDefault(x=>x && x.SeatIndex==n && x.CanCollect);
                    if (!k || !ValidSeat(n)) return false;
                    Find<VaultKeyRing>().Add(); k.Collect(player.transform); return true;
                case ActionId.Door:
                    var door=VaultDoor.All.FirstOrDefault(x=>x && x.IsLocked && (x.transform.position-point).sqrMagnitude<.04f);
                    var keys=Find<VaultKeyRing>();
                    if (!door || !keys || !keys.TryUse()) return false;
                    if (door.Unlock()) return true;
                    keys.Add(); break;
                case ActionId.TakeModule:
                    var exhibit=VaultModuleExhibit.All.FirstOrDefault(x=>x && x.Available && x.Module!=null && x.Module.id==key &&
                        (x.transform.position-point).sqrMagnitude<.04f);
                    if(!exhibit) return false;
                    Find<ModuleCollection>().MarkFound(key); exhibit.Take(player.transform); return true;
                case ActionId.Equip:
                    var modules=Find<ModuleCollection>();
                    if (!string.IsNullOrEmpty(key) && !modules.IsFound(modules.Catalog.Find(key))) return false;
                    Find<ModuleLoadout>().SetActive(string.IsNullOrEmpty(key)?null:key); return true;
                case ActionId.Stash:
                    var stash=SeatStashPickup.All.FirstOrDefault(x=>x && x.SeatIndex==n && x.CanCollect);
                    if(!stash || !ValidSeat(n)) return false;
                    stash.Collect(player.transform);
                    var stats=SeatStashCollector.Instance;
                    long value=(long)Math.Round(SeatStashCollector.ValueOf(stash.Coins)*(double)stash.ValueScale);
                    wallet.Add(value);
                    if(stats) stats.ImportTotals(stats.FoundCount+1,stats.EarnedCents+value);
                    return true;
                case ActionId.Litter: return CollectLitter(n);
            }
            return false;
        }
        void Execute(Peer source,BinaryReader r)
        {
            ActionId a=(ActionId)r.ReadByte(); string key=r.Text(); int n=r.ReadInt32(); long cost=r.ReadInt64(); var pos=r.Vec();
            bool success=Purchase(a,key,n,cost,pos);
            if(success) SaveSystem.MarkDirty(3f);
            nextProgress=nextBalance=0;
            if(a==ActionId.BotFuel || a==ActionId.CartFuel) return;
            if(a!=ActionId.Fuel && a!=ActionId.Litter) sentProgress=null;
            void Reply(BinaryWriter w){w.Write((byte)a);w.Write(success);w.Write(key);w.Write(n);w.Write(cost);}
            if(a==ActionId.Litter && success)Send(Op.Result,Reply);
            else Tell(source,Op.Result,Reply);
        }
        void Result(BinaryReader r)
        {
            ActionId a=(ActionId)r.ReadByte(); bool ok=r.ReadBoolean(); string key=r.Text(); int n=r.ReadInt32();
            pending.Remove(a+"|"+key);
            if (a==ActionId.Litter) { if(ok) CollectLitter(n); return; }
            long cost=r.ReadInt64();
            if (!ok)
            {
                if(a==ActionId.Fuel && fuel && fuel.PricePerLiterCents>0)
                    fuel.SetNormalized(Mathf.Clamp01(fuel.Normalized-(float)cost/fuel.PricePerLiterCents/Mathf.Max(.01f,fuel.CapacityLiters)));
                if(a!=ActionId.Stash && a!=ActionId.Key)
                    Notice(T("Состояние изменилось. Покупка не списана.","State changed. No charge for this request."));
                last=null;
                return;
            }
            if(a==ActionId.Tool)
            {
                var item=shop.Catalog.items.FirstOrDefault(x=>x!=null && x.id==key);
                if(item!=null) { inventory.Add(item.tool); inventory.Select(item.tool); Changed(shop); }
            }
        }
        void TickProgress()
        {
            if(!owner)
            {
                if(clock>=nextPour) {nextPour=clock+.12f;SendPour();}
                if (gasCost>0 && clock>=nextGas)
                {
                    nextGas=clock+.12f;
                    Request(ActionId.Fuel,"",0,gasCost);
                    gasCost=0;
                }
                return;
            }
            if(clock>=nextBalance)
            {
                nextBalance=clock+.065f;
                long debt=GasDebt.Instance ? GasDebt.Instance.DebtCents : 0;
                if(sentCents!=wallet.Cents || sentDebt!=debt || clock>=refresh)
                {
                    sentCents=wallet.Cents; sentDebt=debt;
                    Send(Op.Economy,w=>{w.Write(sentCents);w.Write(sentDebt);w.Write(SaveRunner.Instance.StadiumSeconds);});
                }
            }
            if (clock<nextProgress) return;
            nextProgress=clock+.24f;
            var state=new Shared {levels=upgrades.CaptureJson(),tools=shop.CaptureJson(),
                vault=Section<VaultSaveSection>()?.CaptureJson(),stash=Section<StashSaveSection>()?.CaptureJson(),
                goals=Section<GoalsSaveSection>()?.CaptureJson()};
            string json=JsonUtility.ToJson(state);
            if (json!=sentProgress || clock>=refresh)
            {
                sentProgress=json;
                if (clock>=refresh) {refresh=clock+5; sentCents=-1;}
                SendBlob(Op.Progress,json);
            }
        }
        void ReadBalance(BinaryReader r)
        {
            long cents=r.ReadInt64(), debt=r.ReadInt64();
            double seconds=r.ReadDouble();
            if(seconds>=0 && seconds<1e10) hostTime=seconds;
            long local=Math.Max(0,cents-gasCost-buildCost-heldCost);
            if(wallet.Cents!=local) wallet.SetCents(local);
            if(GasDebt.Instance && GasDebt.Instance.DebtCents!=debt) GasDebt.Instance.SetDebt(debt);
        }
        void ApplyProgress(string text)
        {
            var s=JsonUtility.FromJson<Shared>(text);
            if(!string.IsNullOrEmpty(s.levels) && s.levels!=upgrades.CaptureJson())
            {
                Import(upgrades,s.levels);
                Changed(upgrades);
            }
            if(!string.IsNullOrEmpty(s.tools) && s.tools!=last?.tools)
            {
                var data=JsonUtility.FromJson<ToolsState>(s.tools);
                foreach(var item in shop.Catalog.items)
                    if(item!=null && item.tool && data.owned.Contains(item.id)) inventory.Add(item.tool);
                Changed(shop);
            }
            if(!string.IsNullOrEmpty(s.goals) && s.goals!=last?.goals && Section<GoalsSaveSection>() is GoalsSaveSection g)
                Import(g,s.goals,"Restore");
            if(!string.IsNullOrEmpty(s.vault)) SyncVault(JsonUtility.FromJson<VaultState>(s.vault));
            if(!string.IsNullOrEmpty(s.stash)) SyncStash(JsonUtility.FromJson<StashState>(s.stash));
            last=s;
        }
        void SyncVault(VaultState v)
        {
            var ring=Find<VaultKeyRing>(); if(ring && ring.Count!=v.keys) ring.SetCount(v.keys);
            var col=Find<ModuleCollection>(); var load=Find<ModuleLoadout>(); var assign=Find<VaultModuleAssigner>();
            bool redraw=false;
            if(col)
            {
                var found=new List<string>(); col.ExportFound(found);
                if(!new HashSet<string>(found).SetEquals(v.foundModules)) { col.ImportFound(v.foundModules); redraw=true; }
            }
            if(load && (load.ActiveId??"")!=(v.activeModule??"")) load.SetActive(v.activeModule);
            for(int i=0;i<v.openDoors.Count;i++)
            {
                var door=VaultDoor.All.FirstOrDefault(x=>x && (x.transform.position-v.openDoors[i]).sqrMagnitude<.04f);
                if(!door || !door.IsLocked) continue;
                if(assign && i<v.doorModules.Count) assign.SetSaved(door,v.doorModules[i]);
                door.OpenInstant(); redraw=true;
            }
            if(redraw && assign) assign.Reassign();
            var missing=new HashSet<int>(v.lyingKeys);
            foreach(var key in VaultKeyPickup.All.ToArray())
                if(key && !key.Collecting && !missing.Remove(key.SeatIndex)) Destroy(key.gameObject);
            if(missing.Count==0) return;
            var drop=Find<VaultKeyDropper>();
            foreach(int i in missing) if (drop && ValidSeat(i)) drop.SpawnAtSeat(i,true);
        }
        void SyncStash(StashState s)
        {
            var collector=SeatStashCollector.Instance;
            if(collector) collector.ImportTotals(s.found,s.earnedCents);
            var present=new HashSet<int>(s.seats);
            foreach(var pickup in SeatStashPickup.All.ToArray())
                if(pickup && !pickup.Collecting && !present.Remove(pickup.SeatIndex)) Destroy(pickup.gameObject);
            if(present.Count==0) return;
            var drop=Find<SeatStashDropper>();
            foreach(int i in present)
            {
                int index=s.seats.IndexOf(i);
                if (drop && ValidSeat(i) && index<s.coins.Count) drop.SpawnAtSeat(i,s.coins[index],true);
            }
        }
    }
}
