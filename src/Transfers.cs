using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using FireUpTheStadium.Robots;
using FireUpTheStadium.Track;
using FireUpTheStadium.Interaction;
using FireUpTheStadium.Save;

namespace StadiumDuo
{
    public sealed partial class Duo
    {
        static bool pouring;
        readonly Dictionary<RepairBotFuel,float> botsFilled=new Dictionary<RepairBotFuel,float>();
        readonly Dictionary<CartFuel,float> cartsFilled=new Dictionary<CartFuel,float>();
        float nextPour;
        [HarmonyPatch(typeof(RepairBotRefuelInteractor),"Update")]
        static class BotSource
        {
            static void Prefix() => pouring=true;
            static void Finalizer() => pouring=false;
        }
        [HarmonyPatch(typeof(CartRefuelInteractor),"Update")]
        static class CartSource
        {
            static void Prefix() => pouring=true;
            static void Finalizer() => pouring=false;
        }
        [HarmonyPatch(typeof(RepairBotFuel), nameof(RepairBotFuel.AddLiters))]
        static class BotFuel
        {
            static void Postfix(RepairBotFuel __instance,float __result)
            {
                if(!pouring || !Guest || __result<=0)return;
                I.botsFilled.TryGetValue(__instance,out float n);
                I.botsFilled[__instance]=n+__result;
            }
        }
        [HarmonyPatch(typeof(CartFuel),nameof(CartFuel.AddFuel))]
        static class TrainFuel
        {
            static void Postfix(CartFuel __instance,float __result)
            {
                if(!pouring || !Guest || __result<=0)return;
                I.cartsFilled.TryGetValue(__instance,out float n);
                I.cartsFilled[__instance]=n+__result;
            }
        }
        void SendPour()
        {
            foreach(var pair in botsFilled)
                if(pair.Key) Request(ActionId.BotFuel,"",revisions[3],(long)Math.Round(pair.Value*1000000),pair.Key.transform.position);
            foreach(var pair in cartsFilled)
                if(pair.Key) Request(ActionId.CartFuel,"",revisions[0],(long)Math.Round(pair.Value*1000000),pair.Key.transform.position);
            cartsFilled.Clear(); botsFilled.Clear();
        }
        bool AcceptFuel(ActionId action,int revision,long micro,UnityEngine.Vector3 pos)
        {
            if(micro<1 || micro>1000000000) return false;
            float amount=micro/1000000f;
            if(action==ActionId.BotFuel && revision==revisions[3])
            {
                var bot=RepairBotFuel.All.Where(x=>x && (x.transform.position-pos).sqrMagnitude<9)
                    .OrderBy(x=>(x.transform.position-pos).sqrMagnitude).FirstOrDefault();
                if(bot) return bot.AddLiters(amount)>0;
            }
            if(action==ActionId.CartFuel && revision==revisions[0])
            {
                var cart=CartFuel.All.Where(x=>x && (x.transform.position-pos).sqrMagnitude<25)
                    .OrderBy(x=>(x.transform.position-pos).sqrMagnitude).FirstOrDefault();
                if(cart) return cart.AddFuel(amount)>0;
            }
            return false;
        }
        [HarmonyPatch(typeof(SaveRunner),nameof(SaveRunner.StadiumSeconds),MethodType.Getter)]
        static class SharedTime
        {
            static void Postfix(ref double __result) { if(Visiting && I.hostTime>=0) __result=I.hostTime; }
        }
    }
}
