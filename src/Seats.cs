using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;
using FireUpTheStadium.Painting;
using FireUpTheStadium.Seats;
using FireUpTheStadium.Tools;

namespace StadiumDuo
{
    public sealed partial class Duo
    {
        struct Stroke
        {
            internal int seat;
            internal Vector3 from, to;
            internal float radius, amount;
            internal bool brush, manual;
        }
        readonly List<Stroke> strokes = new List<Stroke>(128);
        readonly HashSet<int> changed = new HashSet<int>();
        float nextBatch, nextCheck;
        readonly Dictionary<int,float> masks = new Dictionary<int,float>();
        readonly Dictionary<int,int> merged = new Dictionary<int,int>();
        int epoch;
        int checkIndex;
        static int hand;
        void ResetSeats() { changed.Clear(); strokes.Clear(); merged.Clear(); masks.Clear(); epoch++; nextBatch=nextCheck=0; checkIndex=0; }
        void ChangedSeat(int i,float old,float value)
        {
            if (live && owner && ValidSeat(i))
            {
                changed.Add(i);
                if (value>0 && value<1) masks[i]=Now+.55f;
                else masks.Remove(i);
            }
        }
        bool ValidSeat(int i) => db!=null && i>=0 && i<db.FullStadiumCount && db.IsCounted(i);

        [HarmonyPatch(typeof(ToolUser),"Paint")]
        static class HandStroke
        {
            static void Prefix() => hand++;
            static void Finalizer() => hand--;
        }
        [HarmonyPatch(typeof(SeatPaintAtlas),nameof(SeatPaintAtlas.AddStroke))]
        static class StrokePatch
        {
            static bool Prefix(int seatIndex,Vector3 localFrom,Vector3 localTo,float radius,float amount,bool brush,float manualSeconds)
            {
                if (!I || !I.live || I.applying || !I.ValidSeat(seatIndex)) return true;
                bool manual = hand>0 || brush;
                if (!I.owner && !manual) return false;
                if (amount>0 && !I.db.IsRestored(seatIndex) && I.strokes.Count<8192)
                    I.QueueStroke(new Stroke {seat=seatIndex,from=localFrom,to=localTo,radius=Mathf.Min(radius,64),amount=Mathf.Min(amount,32),brush=brush,manual=manual});
                return true;
            }
        }
        // Guest GPU readbacks are predictive visuals. Money, thresholds and completion come from the owner.
        [HarmonyPatch(typeof(SeatDatabase),nameof(SeatDatabase.SetRestore))]
        static class RestorePatch
        {
            static bool Prefix(SeatDatabase __instance, int index) => !Guest || __instance!=I.db || !I.ValidSeat(index);
        }
        void QueueStroke(Stroke s)
        {
            // Coalesce consecutive movements on a single seat to fit the GPU's one job per seat per frame.
            if (merged.TryGetValue(s.seat,out int i))
            {
                Stroke p=strokes[i];
                float limit=Mathf.Max(.015f,s.radius*.6f);
                if (p.manual==s.manual && p.brush==s.brush && Mathf.Abs(p.radius-s.radius)<.002f &&
                    (p.to-s.from).sqrMagnitude<limit*limit && (p.from-s.to).sqrMagnitude<limit*limit*4)
                {
                    p.to=s.to; p.amount=Mathf.Min(p.amount+s.amount,32); strokes[i]=p; return;
                }
            }
            merged[s.seat]=strokes.Count; strokes.Add(s);
        }
        void SendMask()
        {
            var atlas=SeatPaintAtlas.Instance;
            if(masks.Count==0 || !atlas || !atlas.IsReady || atlas.TileSize>192) return;
            int id=-1;
            foreach(var pair in masks) if(pair.Value<=clock) {id=pair.Key;break;}
            if(id<0) return;
            masks.Remove(id);
            if(db.GetPaintTile(id)<0 || db.IsRestored(id)) return;
            int generation=epoch;
            atlas.RequestMask(id,(seat,data)=>{
                if (generation!=epoch || !owner || !live || data==null || data.Length>40000 || masks.ContainsKey(seat) ||
                    !ValidSeat(seat) || db.IsRestored(seat)) return;
                Send(Op.Mask,w=>{w.Write(seat);w.Write(data.Length);w.Write(data);});
            });
        }
        void ReadMask(BinaryReader r)
        {
            int id=r.ReadInt32(), len=r.ReadInt32();
            var atlas=SeatPaintAtlas.Instance;
            if(!ValidSeat(id) || db.IsRestored(id) || !atlas || !atlas.IsReady || len!=atlas.TileSize*atlas.TileSize ||
                len<=0 || len>40000 || (tool && tool.IsUsing && tool.TargetSeat==id)) return;
            atlas.RestoreMask(id,r.ReadBytes(len));
        }
        void TickSeats()
        {
            if (clock < nextBatch) return;
            nextBatch=clock+.033f;
            for(int start=0;start<strokes.Count;start+=800)
            {
                int count=Math.Min(800,strokes.Count-start);
                Send(Op.Strokes,w=>{
                    w.Write((ushort)count);
                    for(int j=start;j<start+count;j++)
                    {
                        var s=strokes[j];
                        w.Write(s.seat); w.Vec(s.from); w.Vec(s.to);
                        w.Write(s.radius); w.Write(s.amount); w.Write(s.brush); w.Write(s.manual);
                    }
                });
            }
            strokes.Clear(); merged.Clear();
            if (!owner) return;
            SendMask();
            // Sweep a small range at a time to repair drift, including partially restored seats.
            if (clock >= nextCheck)
            {
                nextCheck=clock+.25f;
                int first=checkIndex;
                checkIndex=Math.Min(first+512,db.FullStadiumCount);
                Send(Op.Seats,w=>{
                    w.Write(true); w.Write(first); w.Write((ushort)(checkIndex-first));
                    for(int j=first;j<checkIndex;j++) w.Write(Quantize(db.GetRestore(j)));
                });
                if(checkIndex==db.FullStadiumCount) checkIndex=0;
            }
            if (changed.Count==0) return;
            var ids=new int[changed.Count]; changed.CopyTo(ids); changed.Clear();
            for(int start=0;start<ids.Length;start+=3000)
            {
                int count=Math.Min(3000,ids.Length-start);
                Send(Op.Seats,w=>{
                    w.Write(false); w.Write(0); w.Write((ushort)count);
                    for(int i=start;i<start+count;i++) {w.Write(ids[i]);w.Write(Quantize(db.GetRestore(ids[i])));}
                });
            }
        }
        static ushort Quantize(float f) => f>=1 ? ushort.MaxValue : (ushort)Mathf.Clamp(Mathf.RoundToInt(f*65535),0,65534);
        void ReadSeats(BinaryReader r)
        {
            bool range=r.ReadBoolean(); int start=r.ReadInt32(), n=r.ReadUInt16();
            if (n>3000) throw new InvalidDataException();
            for(int j=0;j<n;j++)
            {
                int i=range ? start+j : r.ReadInt32(); ushort q=r.ReadUInt16();
                if (!ValidSeat(i) || Quantize(db.GetRestore(i))==q) continue;
                float f=q/65535f;
                if (f<1 && f>=db.CompleteThreshold) db.LoadRestore(i,f);
                else db.SetRestore(i,f);
            }
        }
        void ReadStrokes(Peer source,BinaryReader r)
        {
            int n=r.ReadUInt16();
            if (n>800) throw new InvalidDataException();
            var relay=owner && peers.Count>1 ? new List<Stroke>(n) : null;
            for(int j=0;j<n;j++)
            {
                int i=r.ReadInt32(); var a=r.Vec(); var b=r.Vec(); float radius=r.Number(64), amount=r.Number(32);
                bool brush=r.ReadBoolean(), manual=r.ReadBoolean();
                if(!ValidSeat(i) || db.IsRestored(i) || radius<=0 || amount<=0 || (owner && !manual)) continue;
                relay?.Add(new Stroke{seat=i,from=a,to=b,radius=radius,amount=amount,brush=brush,manual=manual});
                if(manual) SeatWorkSource.Mark(i,SeatWorkKind.Manual);
                db.AddHeat(i,Mathf.Min(amount,1));
                SeatPaintAtlas.Instance?.AddStroke(i,a,b,radius,amount,brush,0);
            }
            if(relay!=null && relay.Count>0) Send(Op.Strokes,w=>{
                w.Write((ushort)relay.Count);
                foreach(var s in relay)
                {
                    w.Write(s.seat);w.Vec(s.from);w.Vec(s.to);
                    w.Write(s.radius);w.Write(s.amount);w.Write(s.brush);w.Write(s.manual);
                }
            },true,source);
        }
    }
}
