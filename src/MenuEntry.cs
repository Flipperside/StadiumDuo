using System;
using HarmonyLib;
using UnityEngine;
using FireUpTheStadium.Localization;
using FireUpTheStadium.UI.MainMenu;
using FireUpTheStadium.UI.Upgrades;

namespace StadiumDuo
{
    public sealed partial class Duo
    {
        // Use the menu's own running offset. The game rebuilds this page on a
        // language change and can omit Continue when there is no local save.
        [HarmonyPatch(typeof(MainMenuScreen),"AddButton")]
        static class MultiplayerEntry
        {
            static void Postfix(string name, ref float y, MenuButtonView __result,
                UpgradeTreeSkin ___skin, float ___buttonGap)
            {
                if(name!="NewGame" || !I || !__result || !___skin) return;
                var row=(RectTransform)__result.transform;
                bool russian=Loc.IsReady ? Loc.CurrentCode.StartsWith("ru",StringComparison.OrdinalIgnoreCase) : I.ru;
                MenuButtonView.Create(row.parent,___skin,"Multiplayer",russian?"Мультиплеер":"Multiplayer",
                    row.anchoredPosition.x,y,row.sizeDelta.x,row.sizeDelta.y,MenuUi.Orange,I.OpenPanel,PartyIcon());
                y+=row.sizeDelta.y+___buttonGap;
            }
        }

        // Let the game's own controller navigation focus the dialog while it is open.
        [HarmonyPatch(typeof(MainMenuScreen),"PadScope",MethodType.Getter)]
        static class DialogScope
        {
            static void Postfix(ref Transform __result)
            {
                if(I && I.panel && I.card && I.card.gameObject.activeInHierarchy) __result=I.card;
            }
        }

        static Sprite partyIcon;
        static Sprite PartyIcon()
        {
            if(partyIcon) return partyIcon;
            const int size=96;
            var texture=new Texture2D(size,size,TextureFormat.RGBA32,false)
                {name="Stadium Duo - Players",wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
            var pixels=new Color32[size*size];
            // Two player silhouettes. MenuButtonView applies its own tint and hover animation.
            for(int y=0;y<size;y++)
            for(int x=0;x<size;x++)
            {
                float Disk(float cx,float cy,float radius) =>
                    Mathf.Sqrt((x-cx)*(x-cx)+(y-cy)*(y-cy))-radius;
                float Player(float cx,float cy,float r) =>
                    Mathf.Min(Disk(cx,cy,r),Mathf.Max(Disk(cx,cy-2.95f*r,1.85f*r),14-y));
                float a=Player(34,63,15), b=Player(65,59,13);
                float edge=Mathf.Min(a,Mathf.Max(b,5-a));
                pixels[y*size+x]=new Color32(255,255,255,(byte)(255*Mathf.Clamp01(.5f-edge)));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false,true);
            partyIcon=Sprite.Create(texture,new Rect(0,0,size,size),new Vector2(.5f,.5f));
            partyIcon.hideFlags=HideFlags.HideAndDontSave;
            return partyIcon;
        }
    }
}
