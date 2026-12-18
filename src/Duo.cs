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
        public const string Version = "0.2.1";
        internal const uint AppId = 5563270;
        // UI-only releases keep the same lobby and wire protocol as 0.2.0.
        internal const string BuildKey = "0.2.0-27486494";
        const string AssemblyHash = "13A023734305B7F02F0F26F31B6589D513424D4179FD49290A4A2CE3241183CE";
        internal static Duo I;
        internal static bool Visiting => I != null && I.guestWorld != null;
        internal static bool Guest => Visiting && I.live && !I.applying;
        internal bool InSession => room != 0;
        internal bool CanConnect => compatible && initialized && !InSession && !loading && !SaveSystem.SavingBlocked &&
            !SaveSystem.Suppressed && !SaveRunner.Instance.IsWriting && world.Loaded && !world.Failed && seats.Loaded && !seats.LayoutMismatch;
        internal bool IsOwner => owner;
        bool owner, live, applying, loading, compatible, wasBackground, quitting, transferring;
        ulong room;
        string failure;
        float clock, readyAt;
        SteamLink link;
        SaveFile guestWorld;
        readonly Queue<byte[]> deferred = new Queue<byte[]>();
        int deferredBytes;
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
                Log("Ready • " + Version + " • protocol " + BuildKey + " • F6");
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
                loading = false; live = true; server.Ready=true;
                while (deferred.Count > 0 && failure == null) Decode(server,deferred.Dequeue());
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
                var keyboard=Keyboard.current;
                if (keyboard!=null && keyboard.f6Key.wasPressedThisFrame) { if (panel) ClosePanel(); else OpenPanel(); }
                if (!compatible || quitting) return;
                if (!initialized) Bind();
                if (SteamService.Available && link == null && SteamUtils.GetAppID().m_AppId == AppId)
                {
                    ru = SteamApps.GetCurrentGameLanguage() == "russian" || ru;
                    link = new SteamLink(this);
                    Log("Steam initialized");
                }
                link?.Poll();
                if(InSession) TickPeers();
                if (failure != null)
                {
                    bool showReason=panel && !Visiting;
                    string reason = failure; failure = null;
                    StopSession(reason);
                    if(showReason) OpenPanel();
                    return;
                }
                if (!InSession) return;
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
        internal void Begin(bool host, ulong id,ulong localId,string name)
        {
            room = id; owner = host; live = transferring = backedUp = false;
            localSlot=0;self=localId;localName=CleanName(name);
            wasBackground = Application.runInBackground; Application.runInBackground = true;
            ResetProgress(); ResetSeats(); ResetStructures();
            if (owner && menu && menu.IsOpen) menu.Resume();
            if (host) OpenPanel();
            Log(host ? "Lobby created" : "Lobby joined");
        }
        internal void StopSession(string message)
        {
            bool hadGuest = Visiting;
            if (peers.Count!=0 && failure==null)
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
            peers.Clear();server=null;room = 0; live = false; transferring = false; loading = false;
            deferred.Clear(); deferredBytes = 0;
            DropAvatars(); ResetSeats(); ResetProgress(); ResetStructures();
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
            ClosePanel(); DropAvatars();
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
        void StartWorld(Peer recipient)
        {
            if(!live) {ResetSeats();ResetProgress();InitializeStructures();}
            else CheckLayout();
            recipient.Ready=false;
            recipient.TransferAt=Now;
            var summary = new SaveSummary { cents=wallet.Cents, totalSeats = db.StadiumCount, restoredSeats=db.RestoredCount, progress01=db.Progress01 };
            SaveFile file;
            SaveSystem.FinalCapture = true;
            try { file = SaveSystem.BuildFile(SaveRunner.Instance.PlaySeconds, summary); }
            finally { SaveSystem.FinalCapture = false; }
            file.sections.RemoveAll(s => s.key == "achievements" || s.key == "finale" || SaveFormat.KnownVersion(s.key)<0);
            SendBlob(Op.World, JsonUtility.ToJson(file),recipient);
            recipient.Streaming=true;
            Publish(Capture(),(1<<groups.Length)-1,0,false,false,recipient);
            sentProgress=null; sentCents=-1; nextBalance=nextProgress=0;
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
    }
}
