using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Steamworks;
using FireUpTheStadium.Player;

namespace StadiumDuo
{
    public sealed partial class Duo
    {
        bool panel;
        CursorLockController blocked;
        UnityEngine.EventSystems.EventSystem gameEvents;
        float noticeUntil, listAt;
        string notice="", lobbyInput="";
        List<(string name,CSteamID id)> rooms=new List<(string,CSteamID)>();
        GUIStyle style;
        readonly Color back=new Color(.044f,.067f,.096f,.98f), surface=new Color(.105f,.145f,.19f,.99f),
            muted=new Color(.69f,.76f,.83f), orange=new Color(1f,.56f,.17f), mint=new Color(.34f,.91f,.74f);
        void Notice(string text) { notice=text; noticeUntil=Now+5; }
        void Block(bool on)
        {
            if(on && !gameEvents && UnityEngine.EventSystems.EventSystem.current)
            {
                gameEvents=UnityEngine.EventSystems.EventSystem.current;
                gameEvents.enabled=false;
            }
            if(!on && gameEvents) { gameEvents.enabled=true; gameEvents=null; }
            if (input) input.SetGameplayBlocked(this,on);
            if(input) input.SetDebugHotkeysBlocked(this,on);
            if(on && cursor && cursor!=blocked) { blocked=cursor; blocked.PushLockBlocker(); }
            if(!on && blocked) { blocked.PopLockBlocker(); blocked=null; }
        }
        internal void OpenPanel() {
            if (FireUpTheStadium.Localization.Loc.IsReady)
                ru = FireUpTheStadium.Localization.Loc.CurrentCode.StartsWith("ru",StringComparison.OrdinalIgnoreCase);
            panel=true; Block(true); listAt=0; }
        void ClosePanel() { if(panel){ panel=false; Block(false); } }
        static void Fill(Rect area,Color color)
        {
            Color old=GUI.color; GUI.color=color; GUI.DrawTexture(area,Texture2D.whiteTexture); GUI.color=old;
        }
        void Label(Rect rect,string text,int size,Color color,bool bold=false,TextAnchor anchor=TextAnchor.MiddleLeft)
        {
            style.fontSize=size; style.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
            style.normal.textColor=color; style.alignment=anchor;
            GUI.Label(rect,text,style);
        }
        bool Button(float x,float y,float width,string text,bool primary=false,bool enabled=true)
        {
            var r=new Rect(x,y,width,42);
            bool hover=enabled && r.Contains(Event.current.mousePosition);
            Color bg=primary && enabled ? orange : surface;
            Fill(r,hover?Color.Lerp(bg,Color.white,.15f):bg);
            Label(r,text,15,!enabled?muted:primary?back:Color.white,true,TextAnchor.MiddleCenter);
            return enabled && GUI.Button(r,GUIContent.none,GUIStyle.none);
        }
        string PeerName => (link?.Name ?? T("Напарник","Teammate")).Replace("\n"," ").Replace("\r"," ");
        void OnGUI()
        {
            if(quitting) return;
            style ??= new GUIStyle(GUI.skin.label) {richText=false,wordWrap=false,clipping=TextClipping.Clip,padding=new RectOffset()};
            GUI.depth=-9000;
            float scale=Mathf.Clamp(Mathf.Min(Screen.width/1250f,Screen.height/850f),.65f,2.1f);
            var matrix=GUI.matrix; var color=GUI.color;
            try
            {
                GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1)); GUI.color=Color.white;
                float W=Screen.width/scale,H=Screen.height/scale;
                if(live && !panel && !loading) DrawTag(W,H,scale);
                if (!panel && ((menu && menu.IsOpen) || InSession || loading || Now<noticeUntil))
                {
                    bool status=Now<noticeUntil;
                    string msg=status ? notice : loading ? T("Загрузка стадиона…","Loading stadium…") :
                        live ? PeerName+"    "+ping+" ms    ·    F6" : InSession ? T("Ожидание друга  ·  F6","Waiting for friend  ·  F6") : T("КООПЕРАТИВ    F6","CO-OP    F6");
                    float width=status?500:live?285:220;
                    var r=new Rect((W-width)*.5f,H-54,width,36);
                    Fill(r,back); Fill(new Rect(r.x,r.y,4,r.height),live?mint:orange);
                    Label(r,msg,14,Color.white,true,TextAnchor.MiddleCenter);
                    if(menu && menu.IsOpen && GUI.Button(r,GUIContent.none,GUIStyle.none)) OpenPanel();
                }
                if (!panel) return;
                float w=502,h=430;
                float x=(W-w)*.5f,y=(H-h)*.5f;
                Fill(new Rect(0,0,W,H),new Color(.01f,.018f,.033f,.48f));
                GUI.BeginGroup(new Rect(x,y,w,h));
                try { DrawPanel(); } finally { GUI.EndGroup(); }
            }
            finally { GUI.color=color; GUI.matrix=matrix; }
        }
        void DrawPanel()
        {
            Fill(new Rect(0,0,502,430),back);
            Fill(new Rect(0,0,502,4),orange);
            for (int i=0;i<3;i++) Fill(new Rect(25+i*9,33-i*5,6,14+i*5),orange);
            Label(new Rect(65,13,320,46),"STADIUM  DUO",23,Color.white,true);
            if(Button(433,14,47,"F6")) ClosePanel();
            Fill(new Rect(24,68,454,1),surface);
            string state= !compatible ? T("Другая версия игры","Unsupported build") :
                link==null ? T("Запустите игру через Steam","Launch from Steam") :
                link.Busy ? T("Подключаемся…","Connecting…") :
                loading || transferring ? T("Синхронизация…","Syncing…") :
                !InSession ? T("Игра вдвоём через Steam","Two players via Steam") :
                !live ? T("Ожидание друга","Waiting for friend") :
                owner ? T("Вы хост","Hosting") : T("Вы в гостях","Guest");
            Label(new Rect(25,79,445,34),state,19,live?mint:Color.white,true);
            if (link==null || !compatible || loading || link.Busy)
            {
                Label(new Rect(25,122,452,38),!compatible?"Steam 1.0.5  /  27486494":T("Дождитесь загрузки игры и Steam.","Wait for the game and Steam to load."),14,muted);
            }
            else if (!InSession)
            {
                bool ok=CanConnect;
                if(Button(24,126,454,T("Открыть свой стадион для друга","Host a stadium for a friend"),true,ok)) link.Create();
                Label(new Rect(25,179,454,26),T("СТАДИОНЫ ДРУЗЕЙ","FRIENDS’ STADIUMS"),12,muted,true);
                if(Now>=listAt) { rooms=link.Friends().Take(2).ToList(); listAt=Now+2; }
                int line=0;
                if(link.Invitation.IsLobby() && Button(24,210+line++*46,454,T("Принять приглашение Steam","Accept Steam invite"),true,ok))
                    link.Join(link.Invitation);
                foreach(var entry in rooms)
                {
                    if(line>=2) break;
                    if(Button(24,210+line++*46,454,T("Войти   ·   ","Join   ·   ")+entry.name,false,ok)) link.Join(entry.id);
                }
                if(line==0) Label(new Rect(25,211,452,42),T("Пока пусто. Примите приглашение в Steam.","No sessions yet. Accept an invite in Steam."),15,muted);
                Label(new Rect(25,301,454,24),T("ИЛИ ВСТАВЬТЕ НОМЕР ЛОББИ","OR PASTE A LOBBY ID"),12,muted,true);
                lobbyInput=GUI.TextField(new Rect(24,330,293,38),lobbyInput,20);
                if(Button(326,328,152,T("Войти","Join"),false,ok))
                {
                    if(ulong.TryParse(lobbyInput.Trim(),out ulong id) && new CSteamID(id).IsLobby()) link.Join(new CSteamID(id));
                    else Notice(T("Неверный номер лобби","Invalid lobby ID"));
                }
            }
            else
            {
                Label(new Rect(25,123,448,33),live ? PeerName+"     /     "+ping+" ms" : T("Друг должен установить ту же версию мода.","Your friend needs the same mod version."),16,muted);
                if (owner && Button(24,169,454,T("Пригласить через Steam","Invite via Steam"),true,!paired))
                {
                    if(SteamUtils.IsOverlayEnabled()) link.Invite();
                    else Notice(T("Оверлей выключен. Скопируйте номер лобби.","Overlay disabled. Copy the lobby ID instead."));
                }
                if (!owner && Button(24,169,454,T("Заново загрузить стадион","Resync stadium"),false,live))
                { Send(Op.Rejoin); Notice(T("Запрошена синхронизация","Sync requested")); }
                if(Button(24,220,454,T("Копировать номер   ·   ","Copy lobby ID   ·   ")+room))
                { GUIUtility.systemCopyBuffer=room.ToString(); Notice(T("Номер скопирован","Copied")); }
                Label(new Rect(25,270,448,32),T("Общие деньги, улучшения и строительство.","Shared wallet, upgrades and construction."),15,muted);
                if(Button(24,327,454,owner?T("Закрыть стадион","Close lobby"):T("Вернуться к своей игре","Return to my game")))
                    StopSession(T("Сеанс завершён","Session closed"));
            }
            Label(new Rect(24,381,455,30),Now<noticeUntil?notice:T("Прогресс сохраняется у хоста.   •   v","Host keeps the save.   •   v")+Version,14,Now<noticeUntil?orange:muted);
        }
    }
}
