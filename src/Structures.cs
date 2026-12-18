using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using FireUpTheStadium.Save;
using FireUpTheStadium.Interaction;
using FireUpTheStadium.Goals;
using FireUpTheStadium.Shop;
using FireUpTheStadium.Drones;
using FireUpTheStadium.JetEngine;
using FireUpTheStadium.Robots;
using FireUpTheStadium.Track;
using FireUpTheStadium.Pipes;
using FireUpTheStadium.Environment;

namespace StadiumDuo
{
    public sealed partial class Duo
    {
        // A layout edit is optimistic. A concurrent change to the same group cancels the stale edit.
        // Do not mix moving parts, wallet, player, personal files or Steam data into these revisions.
        static readonly string[][] groups =
        {
            new[]{"rails","carts"}, new[]{"floorCans"}, new[]{"docks"}, new[]{"robots"}, new[]{"bases"},
            new[]{"jets","jetStock"}, new[]{"pipes"}, new[]{"items"}, new[]{"stations"}
        };
        const int Items=7, Stations=8;
        readonly int[] revisions=new int[groups.Length];
        string[] observed;
        long buildCost,heldCost;
        float nextStructure,nextMachine;
        int outstanding, forceGroups;
        bool rebuilding;
        BuildInventory stock;
        JObject Capture()
        {
            var value=JObject.Parse(world.CaptureJson());
            value["items"]=JObject.Parse(stock.CaptureJson())["items"];
            value.Remove("litter"); value.Remove("heldCans");
            return value;
        }
        static string Signature(JObject value,int group)
        {
            var sb=new StringBuilder();
            foreach(string k in groups[group])
            {
                if(!(value[k] is JArray items)) throw new InvalidDataException("Group "+k);
                sb.Append(items.Count).Append('|');
                foreach(var obj in items)
                {
                    if (k=="robots") sb.Append((string)obj["def"]);
                    else if(k=="docks") sb.Append(obj["p"]).Append(obj["drone"]).Append(obj["service"]).Append(obj["droneDef"]);
                    else if (k=="jets") sb.Append(obj["p"]).Append(obj["run"]);
                    else if(k=="carts") sb.Append(obj["def"]).Append(obj["wagons"]);
                    else if(k=="floorCans") continue;
                    else sb.Append(obj.ToString(Formatting.None));
                    sb.Append(';');
                }
            }
            return sb.ToString();
        }
        static string[] Signatures(JObject value) => Enumerable.Range(0,groups.Length).Select(i=>Signature(value,i)).ToArray();
        void ResetStructures()
        {
            stock=null; observed=null; outstanding=forceGroups=dockOffset=0; nextStructure=nextMachine=0; buildCost=heldCost=0;
            Array.Clear(revisions,0,revisions.Length);
        }
        void InitializeStructures()
        {
            ResetStructures(); stock=Section<BuildInventory>();
            if (!stock) throw new InvalidOperationException("No build inventory");
            observed=Signatures(Capture());
            if(owner) forceGroups=(1<<groups.Length)-1;
        }
        void TickStructures()
        {
            if(owner && clock>=nextMachine) { nextMachine=clock+.15f; SendMachines(); }
            if (clock<nextStructure || observed==null || (!owner && outstanding!=0)) return;
            nextStructure=clock+.25f;
            var pipes=Find<PipePlacementController>();
            if(pipes && pipes.IsLaying) return;
            CheckLayout();
        }
        void CheckLayout()
        {
            var data=Capture(); var now=Signatures(data);
            int changes=0;
            for(int i=0;i<groups.Length;i++)
                if(now[i]!=observed[i] && (owner || i!=Stations)) changes|=1<<i;
            if(owner)
            {
                for(int i=0;i<groups.Length;i++) if((changes & (1<<i))!=0) revisions[i]++;
                changes|=forceGroups; forceGroups=0;
            }
            if(changes!=0 || (!owner && buildCost>0))
            {
                if (!owner) { outstanding=changes | (1<<Items); heldCost=buildCost; }
                Publish(data,changes,owner?0:buildCost,false,false);
                buildCost=0;
            }
            observed=now;
        }
        void Publish(JObject data,int mask,long cost,bool ack,bool rejected,Peer only=null,Peer except=null)
        {
            var msg=new JObject {["mask"]=mask,["revision"]=new JArray(revisions),["cost"]=cost,["ack"]=ack,["reject"]=rejected};
            for(int i=0;i<groups.Length;i++)
                if((mask&(1<<i))!=0) foreach(var field in groups[i]) msg[field]=data[field];
            SendBlob(Op.Structures,msg.ToString(Formatting.None),only,except);
        }
        static void ValidateToken(JToken value,int depth=0)
        {
            if (depth>10) throw new InvalidDataException("Layout nesting");
            if (value is JContainer composite)
            {
                if(composite.Count>10000) throw new InvalidDataException("Layout count");
                foreach(var child in composite.Children()) ValidateToken(child,depth+1);
            }
            else if(value.Type==JTokenType.Float || value.Type==JTokenType.Integer)
            {
                if(!(Math.Abs((double)value)<=1e13)) throw new InvalidDataException("Number");
            }
            else if(value.Type==JTokenType.String && ((string)value).Length>128) throw new InvalidDataException("Layout field");
        }
        bool ValidEdit(JObject msg,JObject current,int mask)
        {
            if ((mask & (1<<Stations))!=0) return false;
            for(int i=0;i<groups.Length;i++)
            {
                if((mask&(1<<i))==0) continue;
                if((int)msg["revision"][i]!=revisions[i]) return false;
                foreach(string k in groups[i])
                {
                    if(!(msg[k] is JArray arr) || arr.Count>6000 || Math.Abs(arr.Count-((JArray)current[k]).Count)>1000) return false;
                    foreach(var item in arr)
                    {
                        if(k=="jetStock") { if(!((float)item>=0 && (float)item<=1)) return false; continue; }
                        if(!(item is JObject obj)) return false;
                        if(k=="pipes" && (!(obj["pts"] is JArray pts) || pts.Count<2 || pts.Count>1024)) return false;
                        if(k=="rails" && !((float)obj["len"]>=0 && (float)obj["len"]<500)) return false;
                        if(k=="items" && ((float)obj["stock"]<0 || (float)obj["stock"]>100000 || (float)obj["placedFree"]<0)) return false;
                        if(k=="carts" && (!(obj["wagons"] is JArray wagons) || wagons.Count>256)) return false;
                        if(k!="pipes" && k!="items" && (!(obj["p"] is JObject p) || Position(p).sqrMagnitude>1000000)) return false;
                    }
                }
            }
            return true;
        }
        static Vector3 Position(JToken p) => new Vector3((float)p["x"],(float)p["y"],(float)p["z"]);
        void ReadStructure(Peer source,string json)
        {
            if(observed==null) return;
            var msg=JObject.Parse(json);
            ValidateToken(msg);
            int mask=(int)msg["mask"];
            if(mask<0 || mask>=(1<<groups.Length) || !(msg["revision"] is JArray rev) || rev.Count!=groups.Length)
                throw new InvalidDataException("Layout header");
            if(owner)
            {
                CheckLayout();
                long cost=(long)msg["cost"];
                var current=Capture();
                bool ok=cost>=0 && cost<=wallet.Cents && ValidEdit(msg,current,mask) && !(Find<PipePlacementController>()?.IsLaying??false);
                if(ok)
                {
                    ApplyEdit(msg,mask,current);
                    if(cost>0 && wallet.TrySpend(cost)) ShopSpending.Note(cost);
                    SaveSystem.MarkDirty(2f);
                    for(int i=0;i<groups.Length;i++) if((mask&(1<<i))!=0) revisions[i]++;
                    nextBalance=nextProgress=0; sentCents=-1;
                }
                var state=Capture(); observed=Signatures(state);
                Publish(state,mask|(1<<Items),0,true,!ok,source);
                if(ok) Publish(state,mask|(1<<Items),0,false,false,null,source);
                if(!ok) { sentCents=-1; nextBalance=0; }
            }
            else
            {
                bool ack=(bool)msg["ack"], rejected=(bool)msg["reject"];
                if(!ack && outstanding==0 && buildCost>0) CheckLayout();
                if(ack) {outstanding=0;heldCost=0;}
                var current=Capture();
                var local=Signatures(current);
                int apply=0;
                for(int i=0;i<groups.Length;i++)
                {
                    if((mask&(1<<i))==0) continue;
                    if(!ack && (outstanding&(1<<i))!=0) continue;
                    revisions[i]=(int)rev[i];
                    if(ack && !rejected && local[i]!=observed[i]) continue; // more edits while waiting
                    if(local[i]!=Signature(msg,i) || (rejected && i!=Stations)) apply|=1<<i;
                }
                if(apply!=0) ApplyEdit(msg,apply,current);
                var after=Signatures(Capture());
                for(int i=0;i<groups.Length;i++) if((apply&(1<<i))!=0) observed[i]=after[i];
                if(rejected) { buildCost=0; Notice(T("Стройка изменилась. Повторите размещение.","Layout changed. Place again.")); }
                nextStructure=0;
            }
        }
        static void RemoveParts<T>(IEnumerable<T> objects) where T:Component
        {
            foreach(var obj in objects.ToArray()) if(obj) {obj.gameObject.SetActive(false);Destroy(obj.gameObject);}
        }
        void ApplyEdit(JObject msg,int mask,JObject before)
        {
            bool Has(int i) => (mask & 1<<i)!=0;
            var state=new JObject {["version"]=1,["heldCans"]=0};
            foreach(var group in groups) foreach(var field in group) state[field]=new JArray();
            for(int i=0;i<Items;i++) if(Has(i)) foreach(var k in groups[i]) state[k]=msg[k];
            if(!Has(5)) state["jetStock"]=before["jetStock"];
            if(Has(Stations))
            {
                foreach(var p in (JArray)msg["stations"])
                {
                    var pos=Position(p);
                    var pad=StationPad.All.FirstOrDefault(x=>x && !x.Purchased && (x.transform.position-pos).sqrMagnitude<.04f);
                    if(pad) pad.Build(true);
                }
            }
            if((mask & ((1<<Items)-1))!=0)
            {
                if(Has(0))
                {
                    RemoveParts(GasCanisterProp.All.Where(x=>x && x.Wagon));
                    RemoveParts(CartWagon.All); Find<CartPlacementController>()?.RemoveAll();
                    Find<TrackPlacementController>()?.Layout?.Clear();
                }
                if(Has(1)) RemoveParts(GasCanisterProp.All.Where(x=>x && !x.Wagon && x.GetComponentsInChildren<Collider>().Any(c=>c.enabled)));
                if(Has(2)) { RemoveParts(DroneBrain.All); Find<DroneDockFleet>()?.RemoveAll(); }
                if(Has(3))
                {
                    var existing=(JArray)before["robots"]; var next=(JArray)state["robots"];
                    if(!(bool)msg["reject"] && next.Count>=existing.Count && existing.Select((a,i)=>(string)a["def"]==(string)next[i]["def"]).All(x=>x))
                    {
                        for(int i=0;i<existing.Count;i++) next.RemoveAt(0);
                    }
                    else Find<RepairBotFleet>()?.RemoveAll();
                }
                if(Has(4)) Find<RepairBotFleet>()?.RemoveAllBases();
                if(Has(5)) RemoveParts(JetEngineController.All);
                if(Has(6) || Has(2) || Has(4) || Has(5))
                {
                    if(!Has(6)) state["pipes"]=before["pipes"];
                    foreach(var run in PipeRun.All.ToArray())
                    {
                        if(run.StartConnector && run.StartConnector.Run==run) run.StartConnector.Run=null;
                        if(run.EndConnector && run.EndConnector.Run==run) run.EndConnector.Run=null;
                    }
                    RemoveParts(PipeRun.All);
                }
                state["litter"]=new JArray(Find<LitterSpawner>()?.CollectedToArray()??Array.Empty<int>());
                state.Remove("items");
                rebuilding=true;
                try { Import(world,state.ToString(Formatting.None),"Restore"); }
                finally { rebuilding=false; }
            }
            if(Has(Items))
            {
                var s=new JObject {["version"]=1,["items"]=msg["items"]};
                Import(stock,s.ToString(Formatting.None)); Changed(stock);
            }
        }
        void SendMachines()
        {
            int total=RepairBotBrain.All.Count+DroneBrain.All.Count+TrackCart.All.Count+JetEngineController.All.Count;
            if(total==0 && DroneDock.All.Count==0) return;
            Send(Op.Machines,w=>{
                void Group<T>(IReadOnlyList<T> items,Func<T,float> get) where T:Component
                {
                    int count=Math.Min(items.Count,180);w.Write((byte)count);
                    for(int i=0;i<count;i++)
                    {
                        var obj=items[i];w.Vec(obj.transform.position);w.Write(obj.transform.eulerAngles.y);w.Write(get(obj));
                    }
                }
                Group(RepairBotBrain.All,x=>x.Fuel ? x.Fuel.Liters : -1);
                Group(DroneBrain.All,x=>x.Fuel ? x.Fuel.Liters : -1);
                Group(TrackCart.All,x=>x.GetComponent<CartFuel>()?.Current??-1);
                Group(JetEngineController.All,x=>x.GetComponent<JetEngineFuel>()?.Fill??-1);
                WriteDockFuel(w);
            },false);
            dockOffset += DocksPerUpdate;
        }
        void ReadMachines(BinaryReader r)
        {
            void Group<T>(IReadOnlyList<T> items,Action<T,float> set) where T:Component
            {
                int count=r.ReadByte();
                for(int i=0;i<count;i++)
                {
                    Vector3 pos=r.Vec();float angle=r.Number(361);float level=r.Number(10000000);
                    if(count!=items.Count || !items[i]) continue;
                    var obj=items[i]; if(level>=0) set(obj,level);
                    if((obj.transform.position-pos).sqrMagnitude>.16f)
                        obj.transform.SetPositionAndRotation(pos,Quaternion.Euler(0,angle,0));
                }
            }
            Group(RepairBotBrain.All,(x,v)=>{if(x.Fuel && !x.Fuel.IsRefueling) x.Fuel.SetLiters(v);});
            Group(DroneBrain.All,(x,v)=>x.Fuel?.SetLiters(v));
            Group(TrackCart.All,(x,v)=>{var f=x.GetComponent<CartFuel>(); if(f && !f.IsRefueling) f.SetCurrent(v);});
            Group(JetEngineController.All,(x,v)=>x.GetComponent<JetEngineFuel>()?.SetFill(v));
            ReadDockFuel(r);
        }
    }
}
