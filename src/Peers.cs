using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Steamworks;
using FireUpTheStadium.Save;

namespace StadiumDuo
{
    public sealed partial class Duo
    {
        internal const int Capacity=4;
        // Only the host has multiple peers. A guest has one Steam connection, to the host.
        sealed class Peer
        {
            internal readonly ulong Id;
            internal readonly string Name;
            internal readonly Transfer Blocks = new Transfer();
            internal readonly Queue<byte[]> Outgoing = new Queue<byte[]>();
            internal uint Sent,Received,PoseSent,PoseReceived;
            internal ulong Nonce;
            internal byte Slot;
            internal int Backlog,Ping=-1;
            internal float LastRx,LastPing,LastHello=-10,TransferAt,Joined;
            internal bool Streaming,Ready;
            internal string Error;
            internal Peer(ulong id,string name,float now)
            {
                Id=id;Name=name;Joined=LastRx=LastPing=now;
            }
        }
        readonly Dictionary<ulong,Peer> peers = new Dictionary<ulong,Peer>();
        readonly List<Peer> expired = new List<Peer>(Capacity-1);
        Peer server;
        ulong self;
        bool backedUp;
        int HudPing
        {
            get
            {
                int value=-1;
                foreach(var p in peers.Values)
                    if(p.Ready && p.Error==null) value=Math.Max(value,p.Ping);
                return value;
            }
        }
        internal bool PeerArrived(ulong id,string name)
        {
            if (!InSession || id==0 || id==self) return false;
            if (peers.ContainsKey(id)) return true;
            if (peers.Count >= (owner?Capacity-1:1)) return false;
            var peer=new Peer(id,CleanName(name),Now);
            if(owner)
            {
                peer.Slot=1;
                while(peers.Values.Any(x=>x.Slot==peer.Slot)) peer.Slot++;
            }
            else
            {
                server=peer;
                peer.Nonce=BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(),0)|1;
                peer.Streaming=true;
            }
            peers.Add(id,peer);
            Log("Peer connected • "+peers.Count);
            return true;
        }
        static string CleanName(string name)
        {
            var clean=(name??"").Replace("\n"," ").Replace("\r"," ").Trim();
            if(clean.Length>42) clean=clean.Substring(0,char.IsHighSurrogate(clean[41])?41:42);
            return clean.Length==0?"Player":clean;
        }
        internal void PeerError(ulong id,string reason)
        {
            if(peers.TryGetValue(id,out var p)) p.Error=reason;
        }
        void DropPeer(Peer p)
        {
            if (!owner) {Fail(p.Error);return;}
            peers.Remove(p.Id);
            link?.Forget(p.Id);
            RemoveAvatar(p.Id);
            BroadcastRoster();
            Log("Guest left • "+p.Error+" • remaining "+peers.Count);
            if(!peers.Values.Any(x=>x.Streaming))
            {
                live=false;
                ResetSeats();ResetProgress();ResetStructures();
                if(initialized && SaveSystem.Dirty && !SaveSystem.Suppressed) SaveRunner.Instance.SaveNow(true);
            }
        }
        void TickPeers()
        {
            expired.Clear();
            foreach(var p in peers.Values)
            {
                if(clock-p.LastRx>(p.Ready?25:60) || (!p.Ready && clock-(p.Streaming && owner?p.TransferAt:p.Joined)>100))
                    p.Error=T("Связь потеряна","Connection timed out");
                if(p.Error!=null) { expired.Add(p);continue; }
                if (!owner && !Visiting && !transferring && clock-p.LastHello>2 && initialized)
                {
                    p.LastHello=clock;
                    Tell(p,Op.Hello,w=>{w.Write(BuildKey);w.Write(SeatsSaveSection.LayoutHash(db,db.FullStadiumCount));});
                }
                if(p.Streaming && p.Sent>0 && clock-p.LastPing>1)
                {
                    p.LastPing=clock; Tell(p,Op.Ping,w=>w.Write(clock));
                }
            }
            foreach(var p in expired) DropPeer(p);
        }
        void BroadcastRoster()
        {
            if(!owner)return;
            Send(Op.Roster,w=>{
                w.Write((byte)(1+peers.Values.Count(p=>p.Ready)));
                w.Write(self);w.Write(localName);w.Write((byte)0);
                foreach(var p in peers.Values) if(p.Ready) {w.Write(p.Id);w.Write(p.Name);w.Write(p.Slot);}
            });
        }
        string localName;
        void ReadRoster(BinaryReader r)
        {
            int n=r.ReadByte();
            if(n<1 || n>Capacity)throw new InvalidDataException("Party size");
            var ids=new Dictionary<ulong,(string name,byte slot)>();
            var slots=new HashSet<byte>();
            for(int i=0;i<n;i++)
            {
                ulong id=r.ReadUInt64();string name=CleanName(r.Text());byte slot=r.ReadByte();
                if(id==0 || slot>=Capacity || !slots.Add(slot) || (slot==0)!=(id==server.Id))
                    throw new InvalidDataException("Party slot");
                ids.Add(id,(name,slot));
            }
            if(!ids.ContainsKey(server.Id))throw new InvalidDataException("Host absent");
            foreach(var id in avatars.Keys.ToArray()) if(!ids.ContainsKey(id)) RemoveAvatar(id);
            foreach(var entry in ids)
                if(entry.Key==self) localSlot=entry.Value.slot;
                else AddAvatar(entry.Key,entry.Value.name,entry.Value.slot);
        }
        void SendBlob(Op op,string text,Peer only=null,Peer except=null)
        {
            byte[] data=Wire.Pack(text);
            const int step=32000;
            for(int i=0;i<data.Length;i+=step)
            {
                void Chunk(BinaryWriter w) {w.Write(data.Length);w.Write(i);w.Write(data,i,Math.Min(data.Length-i,step));}
                if(only==null) Send(op,Chunk,true,except);
                else Tell(only,op,Chunk);
            }
        }
        void Send(Op op,Action<BinaryWriter> payload=null,bool reliable=true,Peer except=null)
        {
            foreach(var p in peers.Values)
                if(p!=except && p.Streaming && (reliable || p.Ready)) Tell(p,op,payload,reliable);
        }
        void Tell(Peer p,Op op,Action<BinaryWriter> payload=null,bool reliable=true)
        {
            if (p.Error!=null || failure!=null || p.Nonce==0) return;
            var data=Wire.Packet(op,room,p.Nonce,reliable?++p.Sent:++p.PoseSent,payload);
            if(!reliable) {Transmit(p,data,false);return;}
            p.Backlog+=data.Length;
            if(p.Backlog>Wire.MaxBlob*2) { p.Error="Queue full";return; }
            p.Outgoing.Enqueue(data);
        }
        bool Transmit(Peer p,byte[] data,bool reliable)
        {
            return link!=null && link.Send(p.Id,data,reliable);
        }
        void Flush()
        {
            foreach(var p in peers.Values)
            {
                int budget=128*1024;
                while(p.Error==null && p.Outgoing.Count>0 && budget>0 && Transmit(p,p.Outgoing.Peek(),true))
                {
                    int n=p.Outgoing.Dequeue().Length; budget-=n; p.Backlog-=n;
                }
            }
        }
        internal void Receive(ulong source,byte[] data)
        {
            if(!peers.TryGetValue(source,out var p) || p.Error!=null || failure!=null || data.Length<Wire.Header || data.Length>Wire.MaxPacket)return;
            try
            {
                using var r=new BinaryReader(new MemoryStream(data));
                if(r.ReadInt32()!=Wire.Magic || r.ReadUInt64()!=room) return;
                ulong nonce=r.ReadUInt64();
                Op type=(Op)r.ReadByte(); uint seq=r.ReadUInt32();
                if(owner && p.Nonce==0 && type==Op.Hello && seq==1 && nonce!=0) p.Nonce=nonce;
                if(p.Nonce==0 || p.Nonce!=nonce)return;
                if(type==Op.Pose || type==Op.Machines)
                {
                    if(seq<=p.PoseReceived || !p.Ready || !live || loading || !initialized)return;
                    p.PoseReceived=seq;
                }
                else
                {
                    if(seq<=p.Received)return;
                    if(seq!=p.Received+1)throw new InvalidDataException("Reliable sequence gap");
                    p.Received=seq;
                }
                p.LastRx=Now;
                if(type==Op.Bye){p.Error=T("Игрок вышел","Player disconnected");return;}
                if(type==Op.Ping){float t=r.Number(float.MaxValue);Tell(p,Op.Pong,w=>w.Write(t));return;}
                if(type==Op.Pong){p.Ping=Mathf.Clamp(Mathf.RoundToInt((Now-r.Number(float.MaxValue))*1000),0,9999);return;}
                if(loading)
                {
                    if((deferredBytes+=data.Length)>Wire.MaxBlob || deferred.Count>8192)throw new InvalidDataException("Loading queue");
                    deferred.Enqueue(data);return;
                }
                Decode(p,data);
            }
            catch(Exception e)
            {
                Logger.LogWarning(e);
                p.Error="Sync • "+e.GetType().Name;
            }
        }
        void Decode(Peer p,byte[] data)
        {
            using var r=new BinaryReader(new MemoryStream(data));
            r.BaseStream.Position=Wire.Header-5;
            Op type=(Op)r.ReadByte();r.ReadUInt32();
            if(owner && type==Op.Hello)
            {
                if(p.Streaming)return;
                if(!initialized || r.Text()!=BuildKey || r.ReadUInt32()!=SeatsSaveSection.LayoutHash(db,db.FullStadiumCount))
                    throw new InvalidDataException("Version / seat layout");
                if(!backedUp)
                {
                    if((SaveSystem.Dirty || SaveRunner.Instance.IsWriting) && !SaveRunner.Instance.SaveNow(true))
                    {Fail(T("Не удалось сохранить стадион","Could not save stadium"));return;}
                    BackupHost();backedUp=true;
                }
                StartWorld(p);
            }
            else if(!owner && type==Op.World)
            {
                transferring=true;p.Ready=false;p.Joined=Now;
                string file=p.Blocks.Read(type,r);
                if(file!=null)EnterWorld(file);
            }
            else if(live && initialized && p.Streaming)
            {
                if(owner && !p.Ready && type!=Op.Ready)return;
                applying=true;
                try
                {
                    switch(type)
                    {
                        case Op.Ready when owner:
                            if(p.Ready)break;
                            if(r.ReadInt32()!=db.FullStadiumCount)throw new InvalidDataException("Layout");
                            p.Ready=true;AddAvatar(p.Id,p.Name,p.Slot);BroadcastRoster();
                            if(peers.Values.Count(x=>x.Ready)==1) ClosePanel();
                            Log("Guest ready • "+avatars.Count);break;
                        case Op.Roster when !owner: ReadRoster(r);break;
                        case Op.Pose: ReceivePose(p,r);break;
                        case Op.Seats when !owner: ReadSeats(r);break;
                        case Op.Strokes: ReadStrokes(p,r);break;
                        case Op.Mask when !owner: ReadMask(r);break;
                        case Op.Economy when !owner: ReadBalance(r);break;
                        case Op.Command when owner: Execute(p,r);break;
                        case Op.Result when !owner: Result(r);break;
                        case Op.Progress when !owner: {string s=p.Blocks.Read(type,r);if(s!=null)ApplyProgress(s);break;}
                        case Op.Structures: {string s=p.Blocks.Read(type,r);if(s!=null)ReadStructure(p,s);break;}
                        case Op.Machines when !owner: ReadMachines(r);break;
                        case Op.Rejoin when owner: if(Now-p.TransferAt>3)StartWorld(p);break;
                    }
                }
                finally { applying=false; }
            }
        }
    }
}
