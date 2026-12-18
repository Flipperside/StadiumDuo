using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Steamworks;
using UnityEngine;
using FireUpTheStadium.Steam;
using MM = Steamworks.SteamMatchmaking;
using Msg = Steamworks.SteamNetworkingMessages;

namespace StadiumDuo
{
    internal sealed class SteamLink : IDisposable
    {
        const int Channel = 18830;
        const string Tag = "stadiumduo";
        readonly Duo mod;
        readonly IntPtr[] inbox = new IntPtr[32];
        readonly CallResult<LobbyCreated_t> created;
        readonly CallResult<LobbyEnter_t> entered;
        readonly Callback<GameLobbyJoinRequested_t> invites;
        readonly Callback<SteamNetworkingMessagesSessionRequest_t> requests;
        readonly Callback<SteamNetworkingMessagesSessionFailed_t> failures;
        internal CSteamID Lobby, Invitation;
        CSteamID target;
        readonly HashSet<ulong> connected=new HashSet<ulong>();
        readonly HashSet<ulong> departed=new HashSet<ulong>();
        readonly HashSet<ulong> present=new HashSet<ulong>();
        internal int Count => Lobby.IsValid()?MM.GetNumLobbyMembers(Lobby):0;
        internal bool Busy { get; private set; }
        float started, check;
        readonly CSteamID me;
        bool hosting;
        internal SteamLink(Duo owner)
        {
            mod = owner;
            me = SteamUser.GetSteamID();
            created = CallResult<LobbyCreated_t>.Create(Created);
            entered = CallResult<LobbyEnter_t>.Create(Entered);
            requests = Callback<SteamNetworkingMessagesSessionRequest_t>.Create(Accept);
            failures = Callback<SteamNetworkingMessagesSessionFailed_t>.Create(e => {
                mod.PeerError(e.m_info.m_identityRemote.GetSteamID64(),"Steam P2P • " + e.m_info.m_eEndReason);
            });
            invites = Callback<GameLobbyJoinRequested_t>.Create(e => Offer(e.m_steamIDLobby));
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "+connect_lobby" && ulong.TryParse(args[i+1], out ulong n)) Offer(new CSteamID(n));
        }

        void Offer(CSteamID room)
        {
            if (room.IsLobby() && room != Lobby && !Busy && !mod.InSession)
            {
                Invitation = room;
                mod.OpenPanel();
            }
        }
        internal void Create()
        {
            if (Busy || Lobby.IsValid() || !mod.CanConnect) return;
            SteamNetworkingUtils.InitRelayNetworkAccess();
            Busy = true; started = Time.realtimeSinceStartup;
            created.Set(MM.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, Duo.Capacity));
        }
        void Created(LobbyCreated_t result, bool error)
        {
            Busy = false;
            if (error || result.m_eResult != EResult.k_EResultOK) { mod.Fail("Steam • " + result.m_eResult); return; }
            Lobby = new CSteamID(result.m_ulSteamIDLobby);
            hosting = true;
            if (!mod.CanConnect || !MM.SetLobbyData(Lobby, Tag, Duo.BuildKey))
            { mod.Fail("Lobby unavailable"); return; }
            mod.Begin(true,Lobby.m_SteamID,me.m_SteamID,SteamFriends.GetPersonaName());
        }
        internal void Join(CSteamID id)
        {
            if (Busy || Lobby.IsValid() || !id.IsLobby() || !mod.CanConnect) return;
            SteamNetworkingUtils.InitRelayNetworkAccess();
            target = id; Busy = true; started = Time.realtimeSinceStartup;
            entered.Set(MM.JoinLobby(id));
        }
        void Entered(LobbyEnter_t result, bool error)
        {
            Busy = false;
            var id = new CSteamID(result.m_ulSteamIDLobby);
            if (error || result.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
            { mod.Fail(mod.T("Лобби закрыто или заполнено", "Lobby closed or full")); return; }
            Lobby = id;
            var host = MM.GetLobbyOwner(id);
            if (id != target || host == me || !Friend(host) || !mod.CanConnect || MM.GetLobbyData(id, Tag) != Duo.BuildKey)
            { mod.Fail(mod.T("Проверьте дружбу и версии игры и мода", "Check friendship, game and mod versions")); return; }
            Invitation = CSteamID.Nil;
            hosting = false;
            mod.Begin(false,id.m_SteamID,me.m_SteamID,SteamFriends.GetPersonaName());
            SetPeer(host);
        }
        internal void Invite()
        {
            if (Lobby.IsValid() && hosting) SteamFriends.ActivateGameOverlayInviteDialog(Lobby);
        }
        static bool Friend(CSteamID id) => SteamFriends.GetFriendRelationship(id) == EFriendRelationship.k_EFriendRelationshipFriend;
        internal IEnumerable<(string, CSteamID)> Friends()
        {
            const EFriendFlags flags = EFriendFlags.k_EFriendFlagImmediate;
            for (int i = 0, c = SteamFriends.GetFriendCount(flags); i < c; i++)
            {
                CSteamID id = SteamFriends.GetFriendByIndex(i, flags);
                if (SteamFriends.GetFriendGamePlayed(id, out var info) && info.m_gameID.AppID().m_AppId == Duo.AppId && info.m_steamIDLobby.IsLobby())
                    yield return (SteamFriends.GetFriendPersonaName(id), info.m_steamIDLobby);
            }
        }
        bool IsMember(CSteamID id)
        {
            if (!Lobby.IsValid() || id == me || !Friend(id)) return false;
            if (MM.GetLobbyOwner(Lobby) != (hosting ? me : id)) return false;
            for (int i = 0; i < MM.GetNumLobbyMembers(Lobby); i++) if (MM.GetLobbyMemberByIndex(Lobby,i) == id) return true;
            return false;
        }
        void Accept(SteamNetworkingMessagesSessionRequest_t e)
        {
            var id = e.m_identityRemote.GetSteamID();
            if (IsMember(id) && SetPeer(id))
            {
                Msg.AcceptSessionWithUser(ref e.m_identityRemote);
            }
        }
        bool SetPeer(CSteamID id)
        {
            ulong key=id.m_SteamID;
            if(departed.Contains(key))return false;
            if(connected.Contains(key))return true;
            if(!mod.PeerArrived(key,SteamFriends.GetFriendPersonaName(id)))return false;
            connected.Add(key);
            return true;
        }
        internal void Forget(ulong key)
        {
            if(!connected.Remove(key))return;
            if(present.Contains(key))departed.Add(key);
            if(SteamService.Available)
            {
                var id=new SteamNetworkingIdentity();id.SetSteamID64(key);
                Msg.CloseSessionWithUser(ref id);
            }
        }
        void Refresh()
        {
            present.Clear();
            if(hosting && MM.GetLobbyOwner(Lobby)!=me){mod.Fail("Lobby owner changed");return;}
            for(int i=0;i<MM.GetNumLobbyMembers(Lobby);i++)
            {
                var id=MM.GetLobbyMemberByIndex(Lobby,i);
                if(!IsMember(id))continue;
                present.Add(id.m_SteamID);
                if(hosting && !connected.Contains(id.m_SteamID) && SetPeer(id))
                {
                    var remote=new SteamNetworkingIdentity();remote.SetSteamID(id);
                    Msg.AcceptSessionWithUser(ref remote);
                }
            }
            departed.RemoveWhere(key=>!present.Contains(key));
            foreach(var key in connected)
                if(!present.Contains(key))mod.PeerError(key,mod.T("Игрок вышел","Player disconnected"));
        }
        internal void Poll()
        {
            float now = Time.realtimeSinceStartup;
            if (Busy && now - started > 25) { mod.Fail("Steam timeout"); return; }
            if (!Lobby.IsValid()) return;
            if (now >= check)
            {
                check = now + .4f;
                Refresh();
            }
            if(connected.Count==0)return;
            for (int batch = 0; batch < 4; batch++)
            {
                int n = Msg.ReceiveMessagesOnChannel(Channel, inbox, inbox.Length);
                try
                {
                    for (int i = 0; i < n; i++)
                    {
                        var msg = SteamNetworkingMessage_t.FromIntPtr(inbox[i]);
                        ulong source=msg.m_identityPeer.GetSteamID64();
                        if(msg.m_cbSize<Wire.Header || msg.m_cbSize>Wire.MaxPacket || !connected.Contains(source))continue;
                        byte[] bytes = new byte[msg.m_cbSize];
                        Marshal.Copy(msg.m_pData, bytes, 0, bytes.Length);
                        mod.Receive(source,bytes);
                    }
                }
                finally { for (int i = 0; i < n; i++) SteamNetworkingMessage_t.Release(inbox[i]); }
                if (n != inbox.Length) break;
            }
        }
        internal bool Send(ulong key, byte[] packet, bool reliable)
        {
            if(!connected.Contains(key))return false;
            var id = new SteamNetworkingIdentity(); id.SetSteamID64(key);
            var pin = GCHandle.Alloc(packet, GCHandleType.Pinned);
            try
            {
                var result = Msg.SendMessageToUser(ref id, pin.AddrOfPinnedObject(), (uint)packet.Length,
                    reliable ? Constants.k_nSteamNetworkingSend_ReliableNoNagle : Constants.k_nSteamNetworkingSend_UnreliableNoDelay, Channel);
                if (reliable && result != EResult.k_EResultOK && result != EResult.k_EResultLimitExceeded) mod.PeerError(key,"Steam • " + result);
                return result == EResult.k_EResultOK;
            }
            finally { pin.Free(); }
        }
        internal void Leave()
        {
            created.Cancel(); entered.Cancel();
            if (SteamService.Available)
            {
                foreach(ulong key in connected)
                {
                    var id=new SteamNetworkingIdentity();id.SetSteamID64(key);
                    Msg.CloseSessionWithUser(ref id);
                }
                if (Lobby.IsValid()) MM.LeaveLobby(Lobby);
            }
            connected.Clear();departed.Clear();present.Clear(); Lobby = CSteamID.Nil; Busy = false; hosting = false;
        }
        public void Dispose()
        {
            Leave(); created.Dispose(); entered.Dispose(); requests.Dispose(); failures.Dispose(); invites.Dispose();
        }
    }
}
