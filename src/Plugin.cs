using BepInEx;
using BepInEx.Logging;
using HowToFish.ModMenu.Core;
using HowToFish.ModMenu.UI;
using UnityEngine;

namespace HowToFish.ModMenu;

[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
public class Plugin : BaseUnityPlugin
{
    internal static new ManualLogSource Logger;

    private void Awake()
    {
        Logger = base.Logger;
        try
        {
            // must precede every bind: setting<bind> reaches configfile.bind through the open
            // generic, which has no per-type branch, so an unregistered converter throws there
            Bind.RegisterConverter();
            // bepinex writes the whole cfg on every entry set by default, which makes a slider
            // drag one disk write per frame; the mod saves at explicit commit points instead
            Config.SaveOnConfigSet = false;
            FeatureManager.Init(Config, Logger);
            MenuRenderer.Init(Config);
            var host = new GameObject("howtofish.modmenu.host") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(host);
            host.AddComponent<ModMenuHost>();
            // features activate only once the frame loop is up, so a failure above can never leave
            // patches live and features enabled with no menu to switch them off
            FeatureManager.ActivatePersisted();
            // binding no longer writes the cfg, so materialize it here for first-run hand editing
            FeatureManager.SaveConfig();
            Logger.LogInfo($"{MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION} loaded");
        }
        catch (System.Exception e)
        {
            Logger.LogError($"{MyPluginInfo.PLUGIN_NAME} startup failed\n{e}");
        }
    }
}
