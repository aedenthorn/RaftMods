using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using System;
using System.IO;
using System.Reflection;
using UnityEngine.UI;

namespace RememberJoinType
{
    [BepInPlugin("aedenthorn.RememberJoinType", "Remember Join Type", "0.2.1")]
    public class BepInExPlugin: BaseUnityPlugin
    {
        public static BepInExPlugin context;

        public static ConfigEntry<bool> modEnabled;
        public static ConfigEntry<bool> isDebug;

        public static void Dbgl(string str = "", BepInEx.Logging.LogLevel level = BepInEx.Logging.LogLevel.Debug, bool pref = false)
        {
            if (isDebug.Value)
                context.Logger.Log(level, (pref ? typeof(BepInExPlugin).Namespace + " " : "") + str);
        }
        public void Awake()
        {
            context = this;
            modEnabled = Config.Bind<bool>("General", "ModEnabled", true, "Enable mod");
			isDebug = Config.Bind<bool>("General", "IsDebug", true, "Enable debug");

            Harmony.CreateAndPatchAll(Assembly.GetExecutingAssembly(), null);
        }


        [HarmonyPatch(typeof(LoadGameBox), "Button_SelectLoad")]
        public static class LoadGameBox_Button_SelectLoad_Patch
        {
            public static void Postfix(LoadGameBox __instance, Dropdown ___authSettingDropdown)
            {
                if (!modEnabled.Value)
                    return;
                Dbgl("Postfix LoadGameBox.Button_SelectLoad");
                var path = Path.Combine(AedenthornUtils.GetAssetPath(context, true), $"{SaveAndLoad.WorldToLoad.name}");
                if (File.Exists(path) && Enum.TryParse<RequestJoinAuthSetting>(File.ReadAllText(path), out RequestJoinAuthSetting setting))
                {
                    Dbgl($"Found saved setting {setting} for world {SaveAndLoad.WorldToLoad.name}");
                    for (int i = 0; i < ___authSettingDropdown.options.Count; i++)
                    {
                        ___authSettingDropdown.value = i;
                        if (__instance.CheckAuthSettingFromDropdown() == setting)
                        {
                            Dbgl($"Set dropdown to {setting} for world {SaveAndLoad.WorldToLoad.name}");
                            return;
                        }
                    }
                }
            }
        }
        [HarmonyPatch(typeof(NewGameBox), nameof(NewGameBox.Button_CreateNewGame))]
        public static class NewGameBox_Button_CreateNewGame_Patch
        {
            public static void Postfix(NewGameBox __instance, Dropdown ___authSettingDropdown)
            {
                if (!modEnabled.Value || ___authSettingDropdown?.options is null)
                    return;
                var path = Path.Combine(AedenthornUtils.GetAssetPath(context, true), SaveAndLoad.CurrentGameFileName);
                if (File.Exists(path) && Enum.TryParse<RequestJoinAuthSetting>(File.ReadAllText(path), out RequestJoinAuthSetting setting))
                {
                    for(int i = 0; i < ___authSettingDropdown.options.Count; i++)
                    {
                        ___authSettingDropdown.value = i;
                        if (__instance.CheckAuthSettingFromDropdown() == setting)
                        {
                            Dbgl($"Set dropdown to {setting} for world {SaveAndLoad.WorldToLoad?.name}");
                            return;
                        }
                    }
                }
            }
        }
        [HarmonyPatch(typeof(Raft_Network), nameof(Raft_Network.HostGame))]
        public static class Raft_Network_HostGame_Patch
        {
            public static void Prefix(RequestJoinAuthSetting joinAuthSetting)
            {
                if (!modEnabled.Value || SaveAndLoad.CurrentGameFileName == null)
                    return;
                Dbgl($"Saving setting {joinAuthSetting} for world {SaveAndLoad.CurrentGameFileName}");
                File.WriteAllText(Path.Combine(AedenthornUtils.GetAssetPath(context, true), SaveAndLoad.CurrentGameFileName), joinAuthSetting.ToString());
            }
        }
    }
}
