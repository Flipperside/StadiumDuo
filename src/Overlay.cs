using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Steamworks;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using FireUpTheStadium.MainMenu;
using FireUpTheStadium.Player;
using FireUpTheStadium.UI.MainMenu;
using FireUpTheStadium.UI.Upgrades;
using static FireUpTheStadium.UI.MainMenu.MenuUi;

namespace StadiumDuo
{
    public sealed partial class Duo
    {
        bool panel;
        int closedFrame=-1, shownPing=-1;
        CursorLockController blocked;
        float noticeUntil, listAt, refreshAt;
        string notice="", viewKey;
        List<(string name,CSteamID id)> rooms=new List<(string,CSteamID)>();
        UpgradeTreeSkin skin;
        RectTransform canvasRoot, shade, card;
        TextMeshProUGUI latency, footer;
        readonly TextMeshProUGUI[] rowNames=new TextMeshProUGUI[Capacity], rowStatus=new TextMeshProUGUI[Capacity];
        readonly Image[] swatches=new Image[Capacity];
        static readonly Color Secondary=new Color(.30f,.34f,.50f);
        [HarmonyPatch(typeof(MainMenuController),"Update")]
        static class ModalInput
        {
            static readonly Func<MainMenuScreen,bool,bool> TickPad =
                (Func<MainMenuScreen,bool,bool>)Delegate.CreateDelegate(typeof(Func<MainMenuScreen,bool,bool>),
                    AccessTools.Method(typeof(MainMenuScreen),"TickPad"));
            static bool Prefix(MainMenuController __instance,MainMenuScreen ___screen)
            {
                if(!I || !I.panel) return !I || I.closedFrame!=Time.frameCount;
                if(__instance.IsOpen && ___screen && ___screen.IsShown && I.card && I.card.gameObject.activeInHierarchy
                    && TickPad(___screen,__instance.SessionStarted)) I.ClosePanel();
                return false;
            }
        }
        void Notice(string text) { notice=text; noticeUntil=Now+5; }
        void Block(bool on)
        {
            if(input) {input.SetGameplayBlocked(this,on);input.SetDebugHotkeysBlocked(this,on);}
            if(on && cursor && cursor!=blocked) { blocked=cursor; blocked.PushLockBlocker(); }
            if(!on && blocked) { blocked.PopLockBlocker(); blocked=null; }
        }
        internal void OpenPanel()
        {
            if (FireUpTheStadium.Localization.Loc.IsReady)
                ru = FireUpTheStadium.Localization.Loc.CurrentCode.StartsWith("ru",StringComparison.OrdinalIgnoreCase);
            if(panel)return;
            panel=true; Block(true); listAt=refreshAt=0; viewKey=null;
        }
        void ClosePanel()
        {
            if(!panel)return;
            panel=false;closedFrame=Time.frameCount;
            if(shade)shade.gameObject.SetActive(false);
            Block(false);
        }
        bool BindUi()
        {
            if(canvasRoot && skin)return true;
            if(!skin)
            {
                var screen=menu ? AccessTools.Field(typeof(MainMenuController),"screen")?.GetValue(menu) as MainMenuScreen : null;
                if(screen)skin=AccessTools.Field(typeof(MainMenuScreen),"skin")?.GetValue(screen) as UpgradeTreeSkin;
                if(!skin)skin=Resources.FindObjectsOfTypeAll<UpgradeTreeSkin>().FirstOrDefault(s=>s && s.font && s.panel);
                if(!skin)return false;
            }
            if(canvasRoot)Destroy(canvasRoot.gameObject);
            canvasRoot=UpgradeUi.Rect("Stadium Duo",null);
            var ui=canvasRoot.gameObject.AddComponent<Canvas>();
            ui.renderMode=RenderMode.ScreenSpaceOverlay;ui.sortingOrder=32000;
            var scale=canvasRoot.gameObject.AddComponent<CanvasScaler>();
            scale.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scale.referenceResolution=new Vector2(1920,1080);
            scale.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            canvasRoot.gameObject.AddComponent<GraphicRaycaster>();
            latency=Label(canvasRoot,"Ping",skin,"",17,Color.white,TextAlignmentOptions.Right);
            var rt=latency.rectTransform;
            rt.anchorMin=rt.anchorMax=rt.pivot=Vector2.one;
            rt.anchoredPosition=new Vector2(-12,-3);rt.sizeDelta=new Vector2(94,24);
            latency.gameObject.SetActive(false);shownPing=-1;
            var dim=UpgradeUi.Image(canvasRoot,"Shade",null,new Color(0,0,0,.62f));
            dim.raycastTarget=true;shade=dim.rectTransform;UpgradeUi.Stretch(shade);
            shade.gameObject.SetActive(false);viewKey=null;
            return true;
        }
        void LateUpdate()
        {
            if(quitting)return;
            // Keep the cursor blocker until the game's Escape handlers have run.
            if(panel && Keyboard.current!=null && Keyboard.current.escapeKey.wasPressedThisFrame) ClosePanel();
            int ms=live && !panel && !loading && !transferring && !(menu && menu.IsOpen) ? HudPing : -1;
            if(!panel && ms<0 && !latency)return;
            try
            {
                if(!BindUi()) { if(menu) ClosePanel(); return; }
                if(shownPing!=ms)
                {
                    shownPing=ms;
                    latency.gameObject.SetActive(ms>=0);
                    if(ms>=0)latency.text=ms+" ms";
                }
                if(!panel || Now<refreshAt)return;
                refreshAt=Now+.20f;
                bool waiting=link==null || link.Busy || loading || !compatible;
                if(!waiting && !InSession && Now>=listAt)
                {
                    rooms=link.Friends().GroupBy(e=>e.Item2).Select(g=>g.First()).Take(3).ToList();
                    listAt=Now+2;
                }
                bool full=owner && link!=null && link.Count>=Capacity;
                string state=waiting ? (!compatible? "version" : link==null?"steam":loading?"load":"busy")
                    : InSession ? owner ? full?"full":"host" : live?"guest":"join"
                    : CanConnect ? "browse" : "load";
                string key=state+"|"+ru;
                if(state=="browse")key+="|"+link.Invitation+"|"+string.Join(",",rooms.Select(f=>f.id.ToString()));
                if(viewKey!=key)
                {
                    BuildCard(state);viewKey=key;
                    shade.gameObject.SetActive(true);
                }
                if(InSession && !waiting) UpdateParty();
                footer.text=Now<noticeUntil?notice:T("Прогресс сохраняется у хоста","Progress is saved by the host");
                footer.color=Now<noticeUntil?Orange:TextDim;
            }
            catch(Exception e)
            {
                Logger.LogWarning(e);ClosePanel();
                if(latency)latency.gameObject.SetActive(false);
                shownPing=-1;
            }
        }
        TextMeshProUGUI Line(string name,string text,float x,float y,float width,float height,float size,
            Color color,TextAlignmentOptions align=TextAlignmentOptions.Center,bool upper=false)
        {
            var label=Label(card,name,skin,text,size,color,align,upper);
            label.richText=false;label.overflowMode=TextOverflowModes.Ellipsis;
            TopLeft(label.rectTransform,x,y,width,height);
            return label;
        }
        void ActionButton(string title,float x,float y,float width,float height,Color color,UnityAction action,float size=25)
        {
            var btn=PlateButton(card,skin,"Action",title,color,size,action);
            btn.interactable=action!=null;
            btn.GetComponentInChildren<TextMeshProUGUI>(true).richText=false;
            TopLeft((RectTransform)btn.transform,x,y,width,height);
        }
        void BuildCard(string state)
        {
            if(card){card.gameObject.SetActive(false);Destroy(card.gameObject);}
            card=UpgradeUi.Image(shade,"Co-op",skin.panel,new Color(.62f,.68f,.86f),true).rectTransform;
            card.anchorMin=card.anchorMax=card.pivot=Vector2.one*.5f;
            card.sizeDelta=new Vector2(824,670);
            Line("Title",T("Кооператив","Co-op"),52,32,720,66,44,Color.white,TextAlignmentOptions.Center,true);
            ActionButton("F6",670,42,98,48,Secondary,ClosePanel,22);
            if(state=="browse")BuildBrowser();
            else if(InSession && (state=="host" || state=="full" || state=="guest" || state=="join"))BuildParty(state);
            else
            {
                string status=state=="version"?T("Кооператив недоступен • см. LogOutput.log","Co-op unavailable • see LogOutput.log"):
                    state=="steam"?T("Запустите игру через Steam","Launch the game through Steam"):
                    state=="busy"?T("Подключение к Steam…","Connecting to Steam…"):
                    T("Загрузка стадиона…","Loading stadium…");
                Line("State",status,52,256,720,80,30,TextDim);
                ActionButton(T("Назад","Back"),252,502,320,64,Secondary,ClosePanel);
            }
            footer=Line("Hint","",52,589,720,44,21,TextDim);
        }
        void BuildBrowser()
        {
            Line("Capacity",T("До 4 игроков через Steam","Up to 4 players via Steam"),52,100,720,40,25,TextDim);
            ActionButton(T("Открыть свой стадион","Host a stadium"),56,159,712,72,Orange,link.Create,29);
            Line("Friends",T("Стадионы друзей","Friends’ stadiums"),56,248,712,44,24,Color.white,TextAlignmentOptions.Left,true);
            int i=0;
            if(link.Invitation.IsLobby())
                ActionButton(T("Принять приглашение Steam","Accept Steam invite"),56,302+64*i++,712,56,Orange,()=>link.Join(link.Invitation));
            foreach(var entry in rooms)
            {
                if(i==3)break;
                if(entry.id==link.Invitation)continue;
                ActionButton(T("Войти   ·   ","Join   ·   ")+CleanName(entry.name),56,302+64*i++,712,56,Navy,()=>link.Join(entry.id),23);
            }
            if(i==0)
            {
                var empty=UpgradeUi.Image(card,"Friends",skin.plate,Navy,true);
                TopLeft(empty.rectTransform,56,302,712,180);
                Line("Empty",T("Пока нет открытых стадионов","No open stadiums yet"),72,340,680,50,27,Color.white);
                Line("Invite",T("Попросите друга пригласить вас через Steam","Ask a friend for a Steam invite"),72,392,680,46,22,TextDim);
            }
            ActionButton(T("Войти по номеру из буфера обмена","Join with lobby ID from clipboard"),56,509,712,64,Secondary,JoinFromClipboard,24);
        }
        void JoinFromClipboard()
        {
            if(ulong.TryParse(GUIUtility.systemCopyBuffer?.Trim(),out ulong id) && new CSteamID(id).IsLobby())link.Join(new CSteamID(id));
            else Notice(T("Сначала скопируйте номер лобби","Copy a lobby ID first"));
        }
        void BuildParty(string state)
        {
            for(int i=0;i<Capacity;i++)
            {
                float y=118+i*66;
                var row=UpgradeUi.Image(card,"Player",skin.plate,Navy,true);
                TopLeft(row.rectTransform,56,y,712,58);
                swatches[i]=UpgradeUi.Image(card,"Uniform",skin.plate,Uniform[i],true);
                TopLeft(swatches[i].rectTransform,78,y+16,26,26);
                rowNames[i]=Line("Name","",122,y+5,400,48,24,Color.white,TextAlignmentOptions.Left);
                rowStatus[i]=Line("Role","",530,y+5,210,48,21,TextDim,TextAlignmentOptions.Right);
            }
            if(owner)
                ActionButton(state=="full"?T("Стадион заполнен","Stadium full"):T("Пригласить через Steam","Invite via Steam"),56,402,712,68,Orange,
                    state=="full"?null:(UnityAction)InviteFriends,27);
            else
                ActionButton(state=="guest"?T("Загрузить стадион заново","Resync stadium"):T("Синхронизация…","Syncing…"),56,402,712,68,Orange,
                    state=="guest"?(UnityAction)(()=>{Send(Op.Rejoin);Notice(T("Запрошена синхронизация","Sync requested"));}):null);
            ActionButton(T("Копировать номер","Copy lobby ID"),56,490,344,68,Secondary,()=>{
                GUIUtility.systemCopyBuffer=room.ToString();Notice(T("Номер лобби скопирован","Lobby ID copied"));
            },23);
            ActionButton(owner?T("Закрыть стадион","Close lobby"):T("Выйти из сеанса","Leave session"),424,490,344,68,Danger,
                ()=>StopSession(T("Сеанс завершён","Session closed")),23);
        }
        void InviteFriends()
        {
            if(SteamUtils.IsOverlayEnabled()) link.Invite();
            else Notice(T("Оверлей выключен. Скопируйте номер лобби.","Overlay disabled. Copy the lobby ID instead."));
        }
        void UpdateParty()
        {
            for(int i=0;i<Capacity;i++)
            {
                bool mine=i==localSlot && (owner || i!=0);
                var a=avatars.Values.FirstOrDefault(x=>x.Slot==i);
                var p=peers.Values.FirstOrDefault(x=>x.Slot==i);
                string name=mine?localName:a?.Name??p?.Name;
                rowNames[i].text=name??T("Свободно","Available");
                rowNames[i].color=name==null?TextDim:Color.white;
                swatches[i].enabled=name!=null;
                string role=i==0?T("Хост","Host"):mine?T("Вы","You"):"";
                if(p!=null)
                {
                    string value=!p.Ready?T("Вход…","Joining…"):p.Ping>=0?p.Ping+" ms":"";
                    if(value!="")role+=(role==""?"":"   ·   ")+value;
                }
                rowStatus[i].text=role;
            }
        }
    }
}
