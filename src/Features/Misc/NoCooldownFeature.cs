using HarmonyLib;
using HowToFish.ModMenu.Core;

namespace HowToFish.ModMenu.Features.Misc;

public sealed class NoCooldownFeature : Feature<NoCooldownFeature>
{
    public override string Name => "No Cooldown";
    public override Tab Tab => Tab.Misc;
    public override string Description => "removes the weapon fire cooldown";

    // patch once, gate on flag: applied at startup, early-outs unless enabled
    [HarmonyPatch(typeof(Weapon), nameof(Weapon.HasCooldown))]
    private static class HasCooldownPatch
    {
        private static bool Prefix(ref bool __result)
        {
            if (Instance == null || !Instance.IsEnabled)
                return true;
            __result = false;
            return false;
        }
    }
}
