using UnityEngine;
using HowToFish.ModMenu.Core.Services;
using HowToFish.ModMenu.UI;

namespace HowToFish.ModMenu.Core;

// the only monobehaviour in the plugin; owns the frame loop and dispatches to plain static classes
public sealed class ModMenuHost : MonoBehaviour
{
    private void Awake()
    {
        Plugin.Logger.LogInfo("mod menu host alive");
    }

    private void Update()
    {
        HotkeyCapture.Tick();
        PlayerCache.Tick();
        CreatureCache.Tick();
        MenuRenderer.CheckToggle();
        FeatureManager.Tick();
    }

    private void LateUpdate()
    {
        FeatureManager.LateTick();
        InputBlocker.Enforce();
    }

    private void OnGUI()
    {
        // world pass on repaint only, before the window so the menu draws on top
        if (UnityEngine.Event.current.type == UnityEngine.EventType.Repaint)
            FeatureManager.WorldGuiTick();
        MenuRenderer.OnGUI();
    }

    private void OnDestroy()
    {
        MenuRenderer.Shutdown();
    }
}
