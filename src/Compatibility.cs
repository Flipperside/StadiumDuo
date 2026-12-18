using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mono.Cecil;
using UnityEngine;
using FireUpTheStadium.Save;
using FireUpTheStadium.MainMenu;
using FireUpTheStadium.Drones;
using FireUpTheStadium.Shop;
using FireUpTheStadium.Upgrades;

namespace StadiumDuo
{
    public sealed partial class Duo
    {
        const string PatchId = "io.github.flipperside.stadiumduo";

        // Resolve game calls against metadata once. No game code is executed by the reader.
        // Compare only what we use, ignoring unrelated additions and implementation changes.
        sealed class GameApi
        {
            readonly Dictionary<string, HashSet<string>> missing = new Dictionary<string, HashSet<string>>();
            internal GameApi(string plugin)
            {
                using var game = ModuleDefinition.ReadModule(typeof(SaveSystem).Assembly.Location);
                using var mod = ModuleDefinition.ReadModule(plugin);
                foreach (var type in mod.GetTypes())
                foreach (var method in type.Methods)
                {
                    if (!method.HasBody) continue;
                    foreach (var op in method.Body.Instructions)
                    {
                        if (!(op.Operand is MemberReference member) || member.DeclaringType == null ||
                            member.DeclaringType.Scope?.Name != game.Assembly.Name.Name ||
                            member.DeclaringType is TypeSpecification) continue;
                        var def = game.GetType(member.DeclaringType.FullName);
                        if (member is MethodReference call && def != null &&
                            def.Methods.Any(m=>m.IsPublic && m.HasThis==call.HasThis && m.FullName==call.FullName)) continue;
                        if (member is FieldReference field && def != null)
                        {
                            var code = op.OpCode.Code;
                            bool isStatic = code == Mono.Cecil.Cil.Code.Ldsfld || code == Mono.Cecil.Cil.Code.Stsfld ||
                                code == Mono.Cecil.Cil.Code.Ldsflda;
                            if (def.Fields.Any(f=>f.IsPublic && f.IsStatic==isStatic && f.FullName==field.FullName)) continue;
                        }
                        if (!(member is FieldReference) && !(member is MethodReference)) continue;
                        if (!missing.TryGetValue(type.Name,out var errors))
                            missing[type.Name]=errors=new HashSet<string>();
                        errors.Add(member.FullName);
                    }
                }
            }

            internal void Check(string part)
            {
                var errors = missing.Where(e=>part==null ? !Optional(e.Key) : e.Key==part)
                                    .SelectMany(e=>e.Value).Distinct().Take(5).ToArray();
                if (errors.Length!=0) throw new MissingMemberException(string.Join(", ",errors));
            }
        }

        static bool Optional(string name) => name==nameof(DockGas) || name==nameof(MultiplayerEntry) ||
            name==nameof(DialogScope) || name==nameof(ModalInput);

        static void Apply(Harmony harmony, Type type)
        {
            var installed=harmony.CreateClassProcessor(type).Patch();
            if (installed==null || installed.Count==0)
                throw new MissingMethodException("Patch target unavailable for " + type.Name);
        }

        bool TryFeature(GameApi api, Type type)
        {
            var harmony = new Harmony(PatchId+"."+type.Name);
            try
            {
                api.Check(type.Name);
                RuntimeHelpers.RunClassConstructor(type.TypeHandle);
                Apply(harmony,type);
                Log(type.Name+" enabled");
                return true;
            }
            catch(Exception e)
            {
                harmony.UnpatchSelf();
                Logger.LogWarning(type.Name+" disabled: "+e.GetBaseException().Message);
                return false;
            }
        }

        void InitializePatches()
        {
            var game=typeof(SaveSystem).Module;
            Log("Game "+Application.version+" • "+game.ModuleVersionId);
            var api = new GameApi(Info.Location);
            bool gas = TryFeature(api,typeof(DockGas));
            // The lobby key includes optional features which affect world simulation.
            BuildKey = Version + (gas ? "-gas-" : "-base-") + game.ModuleVersionId.ToString("N");
            TryFeature(api,typeof(MultiplayerEntry));
            TryFeature(api,typeof(DialogScope));
            TryFeature(api,typeof(ModalInput));

            api.Check(null);
            CheckSaveContracts();
            SetNoMoney=FuelSetter(nameof(DroneFuel.NoMoney));
            SetRefueling=FuelSetter(nameof(DroneFuel.Refueling));
            var core=new Harmony(PatchId);
            try
            {
                foreach (var type in typeof(Duo).GetNestedTypes(BindingFlags.NonPublic|BindingFlags.Public))
                    if (!Optional(type.Name) && type.IsDefined(typeof(HarmonyPatch),false))
                        Apply(core,type);
            }
            catch
            {
                // A partially patched guest must never be able to join.
                core.UnpatchSelf();
                throw;
            }
        }

        static void CheckSaveContracts()
        {
            if (!Equals(AccessTools.Field(typeof(SaveFormat),"Current")?.GetRawConstantValue(),1))
                throw new InvalidDataException("Unknown save format");
            foreach (string key in new[]{"world","seats","wallet","upgrades","tools","build_inventory","player","vault","goals","stash"})
                if (SaveFormat.KnownVersion(key)!=1) throw new InvalidDataException("Unsupported save section "+key);
            var resume=AccessTools.Field(typeof(MainMenuController),"s_enterGameAfterLoad");
            if (resume==null || resume.FieldType!=typeof(bool) || !resume.IsStatic || resume.IsInitOnly)
                throw new MissingFieldException("MainMenuController.s_enterGameAfterLoad");
            if (AccessTools.PropertySetter(typeof(SaveSystem),nameof(SaveSystem.Loaded))==null)
                throw new MissingMethodException("SaveSystem.set_Loaded");

            void Require(Type type,string name,params Type[] args)
            {
                if (AccessTools.DeclaredMethod(type,name,args)==null)
                    throw new MissingMethodException(type.FullName,name);
            }
            Require(typeof(SaveSystem),nameof(SaveSystem.SuppressUntilReload));
            Require(typeof(SaveSystem),nameof(SaveSystem.Boot),typeof(string),typeof(string));
            Require(typeof(SaveRunner),"BeginSave",typeof(bool));
            Require(typeof(WorldSaveSection),"Restore");
            Require(typeof(GoalsSaveSection),"Restore");
            Require(typeof(UpgradeProgress),"Load");
            Require(typeof(BuildInventory),"Load");
        }
    }
}
