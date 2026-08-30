#if DEBUG
using HarmonyLib;
using HowToFish.ModMenu.Core;
using HowToFish.ModMenu.UI;

namespace HowToFish.ModMenu.Features.Debug;

// deliberately broken: proves the patch-failure path (unpatchself rollback + greyed-out listing)
public sealed class BrokenPatchFixture : Feature<BrokenPatchFixture>
{
    public override string Name => "Broken Patch Fixture";
    public override Tab Tab => Tab.Misc;
    public override string Description => "debug fixture: patch targets a method that does not exist";
    public override MenuIcon Icon => MenuIcon.Warning;

    [HarmonyPatch(typeof(Weapon), "MethodThatDoesNotExist")]
    private static class BadPatch
    {
        private static bool Prefix() => true;
    }
}
#endif
