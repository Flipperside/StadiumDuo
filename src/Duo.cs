using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx;
using HarmonyLib;
using Steamworks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using FireUpTheStadium.Player;
using FireUpTheStadium.Steam;
using FireUpTheStadium.Save;
using FireUpTheStadium.MainMenu;
using FireUpTheStadium.Seats;
using FireUpTheStadium.Economy;
using FireUpTheStadium.Upgrades;
using FireUpTheStadium.Shop;
using FireUpTheStadium.Tools;

namespace StadiumDuo
{
    [BepInPlugin("io.github.flipperside.stadiumduo", "Stadium Duo", Version)]
    [BepInProcess("Fire Up the Stadium.exe")]
    public sealed partial class Duo : BaseUnityPlugin
    {
        public const string Version = "0.1.0";
        internal const uint AppId = 5563270;
        internal const string BuildKey = Version + "-27486494";
        const string AssemblyHash = "13A023734305B7F02F0F26F31B6589D513424D4179FD49290A4A2CE3241183CE";
        internal static Duo I;
        internal static bool Visiting => I != null && I.guestWorld != null;
        internal static bool Guest => Visiting && I.live && !I.applying;
        internal bool InSession => room != 0;
        internal bool CanConnect => compatible && initialized && !InSession && !loading && !SaveSystem.SavingBlocked &&
            !SaveSystem.Suppressed && !SaveRunner.Instance.IsWriting && world.Loaded && !world.Failed && seats.Loaded && !seats.LayoutMismatch;
        internal bool IsOwner => owner;
        bool owner, live, applying, loading, compatible, wasBackground, quitting, paired, transferring;
        ulong room;
        string failure;
        uint sent, received, poseSent, poseReceived;
        float lastRx, lastPing, lastHello, transferAt, clock, readyAt;
        int ping;
        SteamLink link;
        SaveFile guestWorld;
        readonly Queue<byte[]> outgoing = new Queue<byte[]>();
        readonly Queue<byte[]> deferred = new Queue<byte[]>();
        int backlog, deferredBytes;
        Transfer transfer = new Transfer();
        internal static T Find<T>() where T : UnityEngine.Object => UnityEngine.Object.FindFirstObjectByType<T>();
        internal static T Section<T>() where T: class, ISaveSection => SaveSystem.RegisteredSections.OfType<T>().FirstOrDefault();
        SeatDatabase db;
        SeatsSaveSection seats;
        WorldSaveSection world;
        MainMenuController menu;
        PlayerTeleport player;
        PlayerInputReader input;
        CursorLockController cursor;
        ToolUser tool;
        ToolInventory inventory;
        ToolShopProgress shop;
        ToolFuel fuel;
        UpgradeProgress upgrades;
        Wallet wallet;
        bool initialized => player && world && seats && wallet && upgrades && shop && inventory && SaveRunner.Instance && SaveSystem.Ready && db != null && db.FullStadiumCount > 0;
        bool ru;
        internal string T(string russian, string english) => ru ? russian : english;
        internal void Log(string text) => Logger.LogInfo(text);
        internal void Fail(string reason) { if (failure == null) { failure = reason; Logger.LogWarning(reason); } }
        float Now => Time.realtimeSinceStartup;
        void Awake()
        {
            I = this;
            ru = Application.systemLanguage == SystemLanguage.Russian;
            try
            {
                using var sha = SHA256.Create();
                string hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(typeof(SaveSystem).Assembly.Location))).Replace("-","");
                if (hash != AssemblyHash) { Logger.LogError("Unsupported game assembly " + hash); return; }
                var harmony = new Harmony("io.github.flipperside.stadiumduo");
                harmony.PatchAll(typeof(Duo).Assembly);
                compatible = true;
                SceneManager.sceneLoaded += SceneChanged;
                Log("Ready • " + BuildKey + " • F6");
            }
            catch(Exception e) { Logger.LogError(e); }
        }
        void SceneChanged(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive) return;
            if (db != null) db.RestoreChanged -= ChangedSeat;
            db = null; player = null; readyAt = Now + .22f;
            if (scene.buildIndex != 0 && InSession) Fail(T("Стадион закрыт", "Stadium closed"));
        }
        void Bind()
        {
            if (Now < readyAt || !SaveSystem.Ready || !SaveRunner.Instance) return;
            readyAt = Now + .25f;
            seats = Section<SeatsSaveSection>(); world = Section<WorldSaveSection>();
            var p = Section<PlayerSaveSection>();
            if (!seats || !seats.Loaded || !world || !world.Loaded || p == null || !p.Loaded || Section<VaultSaveSection>()?.Loaded != true) return;
            menu = Find<MainMenuController>(); player = Find<PlayerTeleport>(); input = Find<PlayerInputReader>(); cursor = Find<CursorLockController>();
            inventory = Find<ToolInventory>(); tool = Find<ToolUser>(); fuel = Find<ToolFuel>();
            upgrades = Section<UpgradeProgress>(); shop = Section<ToolShopProgress>(); wallet = Find<Wallet>();
            if (db != null) db.RestoreChanged -= ChangedSeat;
            db = Find<SeatSystem>()?.Database;
            if (!initialized) return;
            db.RestoreChanged += ChangedSeat;
            Log("Bound • " + db.FullStadiumCount + " seats • " + (Visiting ? "guest" : "local"));
            if (FireUpTheStadium.Localization.Loc.IsReady)
                ru = FireUpTheStadium.Localization.Loc.CurrentCode.StartsWith("ru",StringComparison.OrdinalIgnoreCase);
            if (panel) Block(true);
            if (loading && Visiting)
            {
                if (!SaveSystem.Suppressed || SaveSystem.Loaded != guestWorld || world.Failed || seats.LayoutMismatch || Section<VaultSaveSection>().Failed)
                { Fail("Save / layout mismatch"); return; }
                InitializeStructures();
                loading = false; live = true;
                while (deferred.Count > 0 && failure == null) Decode(deferred.Dequeue());
                deferredBytes = 0;
                Send(Op.Ready, w=>w.Write(db.FullStadiumCount));
                Notice(T("Вы в гостях  •  Сохранение у хоста", "Connected  •  Host saves this stadium"));
            }
            else if (loading) loading = false;
        }
        void Update()
        {
            try
            {
                clock = Now;
                if (Keyboard.current != null && Keyboard.current.f6Key.wasPressedThisFrame) { if (panel) ClosePanel(); else OpenPanel(); }
                if (!compatible || quitting) return;
                if (!initialized) Bind();
                if (SteamService.Available && link == null && SteamUtils.GetAppID().m_AppId == AppId)
                {
                    ru = SteamApps.GetCurrentGameLanguage() == "russian" || ru;
                    link = new SteamLink(this);
                    Log("Steam initialized");
                }
                link?.Poll();
                if (failure != null)
                {
                    string reason = failure; failure = null; StopSession(reason); return;
                }
                if (!InSession) return;
                if (paired)
                {
                    if (clock - lastRx > (live && !transferring ? 25 : 60) || (transferring && owner && clock - transferAt > 90)) { Fail(T("Связь потеряна", "Connection timed out")); return; }
                    if (!owner && !Visiting && !transferring && clock - lastHello > 2)
                    {
                        lastHello = clock;
                        Send(Op.Hello, w=> {w.Write(BuildKey); w.Write(SeatsSaveSection.LayoutHash(db, db.FullStadiumCount));});
                    }
                    if (clock - lastPing > 1) { lastPing = clock; Send(Op.Ping, w=>w.Write(clock)); }
                }
                if (initialized && live)
                {
                    if(!owner && hostTime>=0 && db.Progress01<1) hostTime+=Time.unscaledDeltaTime;
                    TickProgress();
                    TickStructures();
                    TickPose();
                    TickSeats();
                }
                Flush();
            }
            catch (Exception e) { Logger.LogError(e); if (InSession) { try { StopSession("Sync • " + e.GetType().Name); } catch { Fail("Connection lost"); } } }
        }
        internal void Begin(bool host, ulong id)
        {
            room = id; owner = host; paired = live = transferring = false;
            wasBackground = Application.runInBackground; Application.runInBackground = true;
            sent = received = poseSent = poseReceived = 0; ping = 0; lastHello = -10;
            ResetProgress(); ResetSeats(); ResetStructures();
            if (owner && menu && menu.IsOpen) menu.Resume();
            if (host) OpenPanel();
            Log(host ? "Lobby created" : "Lobby joined");
        }
        internal void PeerArrived()
        {
            paired = true; lastRx = Now; lastPing = Now;
            Log("Peer joined lobby");
        }
        internal void StopSession(string message)
        {
            bool hadGuest = Visiting;
            if (paired && failure==null)
            {
                try
                {
                    if (Guest && initialized && !quitting)
                    {
                        SendPour();
                        if(gasCost>0) Request(ActionId.Fuel,"",0,gasCost);
                        if(outstanding==0 && observed!=null) CheckLayout();
                    }
                    Send(Op.Bye); Flush();
                }
                catch(Exception e) { Log(e.Message); }
            }
            link?.Leave();
            ClosePanel();
            if (InSession) Application.runInBackground = wasBackground;
            paired = false; room = 0; live = false; transferring = false; loading = false;
            outgoing.Clear(); deferred.Clear(); deferredBytes = backlog = 0; transfer = new Transfer();
            DropAvatar(); ResetSeats(); ResetProgress(); ResetStructures();
            if (hadGuest && !quitting)
            {
                SaveSystem.SuppressUntilReload();
                guestWorld = null;
                loading = true;
                Reload(false);
            }
            else if (owner && initialized && !quitting && SaveSystem.Dirty && !SaveSystem.Suppressed)
                SaveRunner.Instance.SaveNow(true);
            owner = false;
            Notice(message); Log("Session ended • " + message);
        }
        void OnApplicationQuit()
        {
            quitting = true;
            if (Visiting) SaveSystem.SuppressUntilReload();
            try { link?.Dispose(); } catch { }
            link = null;
        }
        void Reload(bool resume)
        {
            ClosePanel(); DropAvatar();
            AccessTools.Field(typeof(MainMenuController), "s_enterGameAfterLoad").SetValue(null, resume);
            if (db != null) db.RestoreChanged -= ChangedSeat;
            db = null; player = null; readyAt = Now + .3f;
            SceneManager.LoadScene(0);
        }
        void BackupHost()
        {
            string src=SaveSystem.Store?.MainPath;
            if(string.IsNullOrEmpty(src) || !File.Exists(src)) return;
            string dest=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                "StadiumDuo","Backups","Host-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff"));
            Directory.CreateDirectory(dest);
            File.Copy(src,Path.Combine(dest,"save.fus"),false);
        }
        void StartWorld()
        {
            if (transferring && Now - transferAt < 10) return;
            transferring = true; transferAt = Now;
            var summary = new SaveSummary { cents=wallet.Cents, totalSeats = db.StadiumCount, restoredSeats=db.RestoredCount, progress01=db.Progress01 };
            SaveFile file;
            SaveSystem.FinalCapture = true;
            try { file = SaveSystem.BuildFile(SaveRunner.Instance.PlaySeconds, summary); }
            finally { SaveSystem.FinalCapture = false; }
            file.sections.RemoveAll(s => s.key == "achievements" || s.key == "finale" || SaveFormat.KnownVersion(s.key)<0);
            SendBlob(Op.World, JsonUtility.ToJson(file));
            ResetSeats(); ResetProgress(); InitializeStructures();
            live = true;
            Log("World sent • " + file.sections.Count + " sections");
        }
        void EnterWorld(string text)
        {
            var next = JsonUtility.FromJson<SaveFile>(text);
            if (next == null || next.format != 1 || next.gameVersion != Application.version || next.sections == null || next.sections.Count > 16 ||
                next.sections.Any(s=>s==null || s.version != SaveFormat.KnownVersion(s.key) || s.json==null || s.key == "achievements" || s.key=="finale") ||
                new[]{"seats","world","wallet","upgrades","tools"}.Any(k=>next.Find(k)==null))
                throw new InvalidDataException("Incompatible world");
            if (!Visiting && (SaveSystem.Dirty || SaveRunner.Instance.IsWriting) && !SaveRunner.Instance.SaveNow(true))
            { Fail(T("Не удалось сохранить личный прогресс","Could not save your local game")); return; }
            if (Visiting && next.Find("player") != null && Section<PlayerSaveSection>() is PlayerSaveSection old)
                next.Find("player").json = old.CaptureJson() ?? next.Find("player").json;
            SaveSystem.SuppressUntilReload();
            guestWorld = next; transferring = false; live = false; loading = true;
            ResetSeats(); ResetProgress(); ResetStructures();
            Reload(true);
        }
        void SendBlob(Op op, string text)
        {
            byte[] data = Wire.Pack(text);
            const int step = 32000;
            for (int i = 0; i < data.Length; i += step)
                Send(op, w=>{w.Write(data.Length); w.Write(i); w.Write(data, i, Math.Min(data.Length-i,step));});
        }
        void Send(Op op, Action<BinaryWriter> payload = null, bool reliable = true)
        {
            if (!paired || failure!=null) return;
            byte[] data = Wire.Packet(op, room, reliable ? ++sent : ++poseSent, payload);
            if (!reliable) { Transmit(data,false); return; }
            backlog += data.Length;
            if (backlog > Wire.MaxBlob * 2) { Fail("Queue full"); return; }
            outgoing.Enqueue(data);
        }
        bool Transmit(byte[] data, bool reliable)
        {
            return link != null && link.Send(data,reliable);
        }
        void Flush()
        {
            int budget = 128 * 1024;
            while (outgoing.Count != 0 && budget > 0 && Transmit(outgoing.Peek(),true))
            {
                int n = outgoing.Dequeue().Length; budget -= n; backlog -= n;
            }
        }
        internal void Receive(byte[] data)
        {
            if (!paired || failure != null || data.Length < 17 || data.Length > Wire.MaxPacket) return;
            using var r = new BinaryReader(new MemoryStream(data));
            if (r.ReadInt32()!=Wire.Magic || r.ReadUInt64()!=room) return;
            Op type = (Op)r.ReadByte(); uint seq = r.ReadUInt32();
            if (type==Op.Pose || type==Op.Machines)
            {
                if (seq<=poseReceived || !live || loading || !initialized) return;
                poseReceived = seq;
            }
            else
            {
                if (seq<=received) return;
                if (seq!=received+1) throw new InvalidDataException("Reliable sequence gap");
                received = seq;
            }
            lastRx = Now;
            if (type==Op.Bye) { Fail(T("Сеанс завершён","Session closed")); return; }
            if (type==Op.Ping) { float n=r.Number(float.MaxValue); Send(Op.Pong,w=>w.Write(n)); return; }
            if (type==Op.Pong) { ping = Mathf.Clamp(Mathf.RoundToInt((Now-r.Number(float.MaxValue))*1000),0,9999); return; }
            if (loading)
            {
                if ((deferredBytes+=data.Length)>Wire.MaxBlob || deferred.Count>8192) throw new InvalidDataException("Loading queue");
                deferred.Enqueue(data); return;
            }
            Decode(data);
        }
        void Decode(byte[] data)
        {
            using var r = new BinaryReader(new MemoryStream(data));
            r.BaseStream.Position=12; Op type=(Op)r.ReadByte(); r.ReadUInt32();
            if (owner && type==Op.Hello)
            {
                if (r.Text()!=BuildKey || r.ReadUInt32()!=SeatsSaveSection.LayoutHash(db, db.FullStadiumCount)) { Fail("Version / seat layout"); return; }
                if (!live)
                {
                    if ((SaveSystem.Dirty || SaveRunner.Instance.IsWriting) && !SaveRunner.Instance.SaveNow(true))
                    { Fail(T("Не удалось сохранить стадион","Could not save stadium"));return; }
                    BackupHost();
                    StartWorld();
                }
            }
            else if (!owner && type==Op.World)
            {
                transferring=true;
                string file = transfer.Read(type,r);
                if (file!=null) EnterWorld(file);
            }
            else if (live && initialized)
            {
                applying = true;
                try
                {
                    switch(type)
                    {
                        case Op.Ready when owner:
                            if (r.ReadInt32()!=db.FullStadiumCount) throw new InvalidDataException("Layout");
                            transferring=false; ClosePanel(); Notice(T("Друг на стадионе","Friend connected")); Log("Guest ready"); break;
                        case Op.Pose: ReceivePose(r); break;
                        case Op.Seats when !owner: ReadSeats(r); break;
                        case Op.Strokes: ReadStrokes(r); break;
                        case Op.Mask when !owner: ReadMask(r); break;
                        case Op.Economy when !owner: ReadBalance(r); break;
                        case Op.Command when owner: Execute(r); break;
                        case Op.Result when !owner: Result(r); break;
                        case Op.Progress when !owner: { string s=transfer.Read(type,r); if(s!=null) ApplyProgress(s); break; }
                        case Op.Structures: { string s=transfer.Read(type,r); if(s!=null) ReadStructure(s); break; }
                        case Op.Machines when !owner: ReadMachines(r); break;
                        case Op.Rejoin when owner: if (!transferring && Now-transferAt>3) StartWorld(); break;
                    }
                }
                finally { applying = false; }
            }
        }
    }
}
