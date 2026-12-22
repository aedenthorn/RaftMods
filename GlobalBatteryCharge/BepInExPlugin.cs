using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using System;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace GlobalBatteryCharge
{
    [BepInPlugin("aedenthorn.GlobalBatteryCharge", "Global Battery Charge", "0.4.0")]
    public class BepInExPlugin: BaseUnityPlugin
    {
        public static BepInExPlugin context;

        public static ConfigEntry<bool> modEnabled;
        public static ConfigEntry<bool> isDebug;
        public static ConfigEntry<bool> proportionateCharge;
        public static ConfigEntry<int> batteryChargesPerTick;
        public static ConfigEntry<float> batteryPerWindturbine;
        public static ConfigEntry<string> interactCapacityText;
        public static ConfigEntry<string> interactEfficiencyText;

        public static TimerEventer timerEventer = new TimerEventer(15);
        public static FieldInfo efficiencyFi = AccessTools.Field(typeof(WindTurbine), "efficiancy");
        public static FieldInfo displayTextsFi = AccessTools.Field(typeof(DisplayTextManager), "displayTexts");
        public static FieldInfo textComponentFi = AccessTools.Field(typeof(DisplayText), "textComponent");
        public static float currentEfficiency;
        public static int batteryCount;
        public static ModUpdater updater;

        public static void Dbgl(string str = "", BepInEx.Logging.LogLevel level = BepInEx.Logging.LogLevel.Debug, bool pref = false)
        {
            if (isDebug.Value)
                context.Logger.Log(level, (pref ? typeof(BepInExPlugin).Namespace + " " : "") + str);
        }
        public void Awake()
        {
            context = this;
            modEnabled = Config.Bind<bool>("General", "ModEnabled", true, "Enable mod");
			isDebug = Config.Bind<bool>("General", "DebugLogs", false, "Enable debug logs");
            proportionateCharge = Config.Bind<bool>("Options", "ProportionateCharge", true, "Charge supplied is based on how many batteries are being charged.");
            batteryChargesPerTick = Config.Bind<int>("Options", "BatteryChargesPerTick", 1, "Battery charges per charge");
            batteryPerWindturbine = Config.Bind<float>("Options", "BatteryPerWindturbine", 1f, "Batteries per turbine for max efficiency");
            interactCapacityText = Config.Bind<string>("Options", "InteractCapacityText", " ({0}%)", "Interact capacity text");
            interactEfficiencyText = Config.Bind<string>("Options", "InteractEfficiencyText", "\nEfficiency: {0}%\nBatteries Charging: {1}", "Interact efficiency text");

            if (!modEnabled.Value)
                return;
            //proportionateCharge.SettingChanged += SettingChanged;
            //batteryChargesPerTick.SettingChanged += SettingChanged;
            //batteryPerWindturbine.SettingChanged += SettingChanged;
            timerEventer.OnTimerReached += new Action(ChargeBatteries);

            Harmony.CreateAndPatchAll(Assembly.GetExecutingAssembly(), null);
            //updater = new GameObject("GlobalBatteryChargeUpdater").AddComponent<ModUpdater>();
            //updater.InvokeRepeating("UpdateEfficiency", 1, 1);
            //DontDestroyOnLoad(updater);
            InvokeRepeating("UpdateEfficiency", 1, 1);
            Dbgl("Loaded");
        }

        private void SettingChanged(object sender, EventArgs e)
        {
        }

        [HarmonyPatch(typeof(GameManager), "Update")]
        public static class GameManager_Update_Patch
        {
            public static void Postfix()
            {
                if (!modEnabled.Value || !proportionateCharge.Value || !Raft_Network.IsHost)
                    return;

                timerEventer.DoUpdate(Time.deltaTime * currentEfficiency, true);
            }
        }
        public void UpdateEfficiency()
        {
            if (!modEnabled.Value || !proportionateCharge.Value || !Raft_Network.IsHost)
                return;
            GetTotalEfficiency();
        }
        public static void ChargeBatteries()
        {
            var batteries = FindObjectsOfType<Battery>();
            if (batteries.Length == 0)
                return;
            Dbgl($"Charging batteries x{batteries.Length} for {batteryChargesPerTick.Value} charges each");
            foreach (var battery in batteries)
            {
                if (battery != null && !battery.BatterySlotIsEmpty && battery.NormalizedBatteryLeft != 1f)
                {
                    battery.AddBatteryUsesNetworked(batteryChargesPerTick.Value);
                }
            }
        }

        public static void GetTotalEfficiency()
        {
            currentEfficiency = 0;
            foreach (var w in FindObjectsOfType<WindTurbine>())
            {
                currentEfficiency += (float)efficiencyFi.GetValue(w);
            }
            batteryCount = 0;
            foreach (var battery in FindObjectsOfType<Battery>())
            {
                if (battery != null && !battery.BatterySlotIsEmpty && battery.NormalizedBatteryLeft != 1f)
                    batteryCount++;
            }
            if (batteryCount == 0)
            {
                currentEfficiency = 0;
            }
            else
            {
                float load = batteryCount / Math.Min(batteryPerWindturbine.Value, batteryCount);
                //Dbgl($"total power: {currentEfficiency}, total load: {load}");

                currentEfficiency /= load;
            }
        }


        [HarmonyPatch(typeof(WindTurbine), "ChargeBatteries")]
		public static class WindTurbine_ChargeBatteries_Patch
        {
            public static bool Prefix(WindTurbine __instance)
			{
                if (!modEnabled.Value)
					return true;
                if(!proportionateCharge.Value)
                    ChargeBatteries();
                return false;
            }
        }

        public static float timeSinceLastTextUpdate;
        public static string lastText;

        [HarmonyPatch(typeof(Battery), "OnIsRayed")]
		public static class Battery_OnIsRayed_Patch
        {
            public static void Postfix(Battery __instance, CanvasHelper ___canvas)
			{
                if (!modEnabled.Value || __instance.BatterySlotIsEmpty)
					return; 
                if (displayTextsFi is null || textComponentFi is null)
                {
                    Dbgl($"missing field info: {displayTextsFi} {textComponentFi}");
                    return;
                }
                var dts = (DisplayText[])displayTextsFi.GetValue(___canvas.displayTextManager);
                if (dts is null || dts.Length == 0 || dts[0] == null)
                {
                    Dbgl($"missing display text: {dts} {dts?.Length} {(dts?.Length > 0 ? dts[0].ToString() : "-1")}");
                    return;
                }
                var tc = (Text)textComponentFi.GetValue(dts[0]);
                if (string.IsNullOrEmpty(tc?.text))
                {
                    Dbgl($"text is null");
                    return;
                }

                timeSinceLastTextUpdate += Time.deltaTime;
                if(timeSinceLastTextUpdate > 0.5f)
                {
                    timeSinceLastTextUpdate = 0;
                    lastText = string.Format(interactCapacityText.Value, Mathf.RoundToInt((__instance.GetBatteryInstance()?.NormalizedUses ?? 0) * 100)) + string.Format(interactEfficiencyText.Value, Mathf.RoundToInt(currentEfficiency * 100), batteryCount);
                }
                tc.text += lastText;
            }
        }
    }
}
