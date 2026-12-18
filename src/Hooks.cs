using System;
using System.IO;
using HarmonyLib;
using UnityEngine;
using FireUpTheStadium.Save;
using FireUpTheStadium.MainMenu;
using FireUpTheStadium.Steam;
using FireUpTheStadium.Upgrades;
using FireUpTheStadium.Shop;
using FireUpTheStadium.Economy;
using FireUpTheStadium.Interaction;
using FireUpTheStadium.Modules;
using FireUpTheStadium.Vault;
using FireUpTheStadium.Environment;
using FireUpTheStadium.Customization;

namespace StadiumDuo
{
    public sealed partial class Duo
    {
        [HarmonyPatch(typeof(SaveSystem),nameof(SaveSystem.Boot))]
        static class BootPatch
        {
            static void Prefix(ref string root,ref string legacyRoot)
            {
                if (Visiting) root = legacyRoot = Path.Combine(Application.temporaryCachePath,"StadiumDuo","Guest");
            }
            static void Postfix()
            {
                if (!Visiting) return;
                SaveSystem.SuppressUntilReload();
                AccessTools.PropertySetter(typeof(SaveSystem),nameof(SaveSystem.Loaded)).Invoke(null,new object[]{I.guestWorld});
            }
        }
        [HarmonyPatch(typeof(SaveRunner),"BeginSave")]
        static class NoGuestWrite { static bool Prefix() => !Visiting; }
        [HarmonyPatch(typeof(SteamService),nameof(SteamService.UnlockAchievement))]
        static class NoGuestAchievements { static bool Prefix() => !Visiting; }
        [HarmonyPatch(typeof(MainMenuController),"RequestNewGame")]
        static class NoNewGame { static bool Prefix() => LocalOnly(); }
        [HarmonyPatch(typeof(MainMenuController),"RequestLoadBackup")]
        static class NoRestore { static bool Prefix() => LocalOnly(); }
        [HarmonyPatch(typeof(GameSaveFiles),nameof(GameSaveFiles.DeleteProgress))]
        static class NoDelete { static bool Prefix() => LocalOnly(); }
        [HarmonyPatch(typeof(SaveRunner),nameof(SaveRunner.LoadBackup))]
        static class NoBackup { static bool Prefix() => LocalOnly(); }
        [HarmonyPatch(typeof(MainMenuController),"OpenCustomize")]
        static class NoMenuLook { static bool Prefix() => LocalOnly(); }
        [HarmonyPatch(typeof(CustomizationPurchase),nameof(CustomizationPurchase.TryApply))]
        static class NoPaidRepaint { static bool Prefix() => LocalOnly(); }
        static bool LocalOnly()
        {
            if (!I || !I.InSession) return true;
            I.Notice(I.T("Сначала выйдите из кооператива • F6","Leave co-op first • F6")); return false;
        }
        [HarmonyPatch(typeof(SaveSystem),nameof(SaveSystem.TryGetSection))]
        static class SectionPatch
        {
            static bool Prefix(string key,ref string json,ref int version,ref bool __result)
            {
                if(overrideSection=="build_inventory" && key=="world")
                { json="{}"; version=1; __result=true; return false; }
                if (overrideSection!=key || overrideJson==null) return true;
                json=overrideJson; version=SaveFormat.KnownVersion(key); __result=true; return false;
            }
        }
        static string overrideSection, overrideJson;
        static void Import(ISaveSection section,string json,string method="Load")
        {
            overrideSection=section.SaveKey; overrideJson=json;
            try { AccessTools.Method(section.GetType(),method).Invoke(section,null); }
            finally { overrideSection=null; overrideJson=null; }
        }
        static void Changed(object instance)
        {
            (AccessTools.Field(instance.GetType(),"Changed")?.GetValue(instance) as Action)?.Invoke();
        }
        [HarmonyPatch(typeof(UpgradeProgress),nameof(UpgradeProgress.TryBuy))]
        static class BuyPatch
        {
            static bool Prefix(UpgradeProgress __instance,UpgradeCategoryDef c, UpgradeNodeDef n, ref UpgradeBuyResult __result)
            {
                if (!Guest) return true;
                __result=__instance.CanBuy(c,n);
                if (__result==UpgradeBuyResult.Bought)
                    I.Request(ActionId.Upgrade,c.id+"."+n.id,__instance.Level(c,n),__instance.NextPrice(c,n));
                return false;
            }
            static void Postfix() { if (I && I.owner) I.nextProgress=0; }
        }
        [HarmonyPatch(typeof(ToolShopProgress),nameof(ToolShopProgress.Activate))]
        static class ShopPatch
        {
            static bool Prefix(ToolShopProgress __instance,ToolShopItemDef item,ref ToolShopResult __result)
            {
                if (!Guest || __instance.StateOf(item)!=ToolShopItemState.Available) return true;
                long price=__instance.PriceOf(item);
                if (I.wallet.Cents<price) { __result=ToolShopResult.NotEnoughMoney; return false; }
                I.Request(ActionId.Tool,item.id,0,price); __result=ToolShopResult.Bought; return false;
            }
            static void Postfix() { if (I && I.owner) I.nextProgress=0; }
        }

        [HarmonyPatch(typeof(Wallet),nameof(Wallet.Add))]
        static class NoDualEarnings { static bool Prefix() => !Visiting; }
        [HarmonyPatch(typeof(GasPrice),nameof(GasPrice.BuyForMachine))]
        static class NoDualMachineSpend { static bool Prefix() => !Visiting; }
        [HarmonyPatch(typeof(FireUpTheStadium.JetEngine.JetEngineFuel),"Pay")]
        static class NoDualJetSpend { static bool Prefix() => !Visiting; }
        [HarmonyPatch(typeof(BuildShopService),"Pay")]
        static class NoBuildReplayCharge { static bool Prefix() => !I || !I.rebuilding; }
        [HarmonyPatch(typeof(BuildShopService),"GrantGifts")]
        static class NoGuestGift { static bool Prefix() => !Visiting; }
        [HarmonyPatch(typeof(GasRefillInteractor),"Update")]
        static class GasPatch
        {
            static void Prefix() => refilling=true;
            static void Finalizer() => refilling=false;
        }
        [HarmonyPatch(typeof(StationPadInteractor),"Update")]
        static class PadPatch
        {
            static void Prefix(StationPadInteractor __instance) => padInteractor=__instance;
            static void Finalizer() => padInteractor=null;
        }
        static bool refilling;
        static StationPadInteractor padInteractor;
        [HarmonyPatch(typeof(Wallet),nameof(Wallet.TrySpend))]
        static class SpendPatch
        {
            static bool Prefix(ref bool __result)
            {
                if (!Guest || !padInteractor || !padInteractor.Target) return true;
                I.Request(ActionId.Station,"",0,padInteractor.Target.PriceCents,padInteractor.Target.transform.position);
                __result=false; return false;
            }
            static void Postfix(long cents,bool __result)
            {
                if (!Guest || !__result || cents<=0) return;
                if(refilling) I.gasCost+=cents;
                else I.buildCost+=cents;
            }
        }
        [HarmonyPatch(typeof(GasDebt),nameof(GasDebt.Borrow))]
        static class DebtPatch
        {
            static void Postfix(long __result) { if(Guest && refilling) I.gasCost+=__result; }
        }
        [HarmonyPatch(typeof(VaultKeyDropper),"OnRestoreChanged")]
        static class KeyDrops { static bool Prefix()=>!Visiting; }
        [HarmonyPatch(typeof(VaultKeyDropper),"CheckFinalKeys")]
        static class FinalKeys { static bool Prefix()=>!Visiting; }
        [HarmonyPatch(typeof(SeatStashDropper),"OnRestoreChanged")]
        static class StashDrops { static bool Prefix()=>!Visiting; }
        [HarmonyPatch(typeof(VaultKeyPickup),nameof(VaultKeyPickup.Collect))]
        static class TakeKey
        {
            static void Prefix(VaultKeyPickup __instance)
            { if (Guest) I.Request(ActionId.Key,"",__instance.SeatIndex); }
        }
        [HarmonyPatch(typeof(VaultDoor),nameof(VaultDoor.Unlock))]
        static class DoorPatch
        {
            static bool Prefix(VaultDoor __instance,ref bool __result)
            {
                if(!Guest) return true;
                I.Request(ActionId.Door,"",0,0,__instance.transform.position); __result=true; return false;
            }
        }
        [HarmonyPatch(typeof(VaultModuleExhibit),nameof(VaultModuleExhibit.Take))]
        static class ExhibitPatch
        {
            static void Prefix(VaultModuleExhibit __instance)
            { if(Guest && __instance.Module!=null) I.Request(ActionId.TakeModule,__instance.Module.id,0,0,__instance.transform.position); }
        }
        [HarmonyPatch(typeof(ModuleLoadout),nameof(ModuleLoadout.SetActive))]
        static class EquipmentPatch
        {
            static void Prefix(string id) { if(Guest) I.Request(ActionId.Equip,id??""); }
        }
        [HarmonyPatch(typeof(SeatStashPickup),nameof(SeatStashPickup.Collect))]
        static class StashPatch
        {
            static void Prefix(SeatStashPickup __instance) { if(Guest) I.Request(ActionId.Stash,"",__instance.SeatIndex); }
        }
        [HarmonyPatch(typeof(LitterSpawner),nameof(LitterSpawner.Collect))]
        static class TrashPatch
        {
            static void Postfix(in LitterInstance original,bool __result)
            {
                if(!__result || !I || !I.live || I.applying) return;
                int itemId=original.id;
                if(Guest) I.Request(ActionId.Litter,"",itemId);
                else I.Send(Op.Result,w=>{w.Write((byte)ActionId.Litter); w.Write(true); w.Write(""); w.Write(itemId);});
            }
        }
    }
}
