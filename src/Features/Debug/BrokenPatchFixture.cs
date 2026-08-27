#if DEBUG
using HarmonyLib;
using HowToFish.ModMenu.Core;

namespace HowToFish.ModMenu.Features.Debug;

// deliberately broken: proves the patch-failure path (unpatchself rollback + greyed-out listing)
public sealed class BrokenPatchFixture : Feature<BrokenPatchFixture>
{
    public override string Name => "Broken Patch Fixture";
    public override Tab Tab => Tab.Misc;
    public override string Description => "debug fixture: patch targets a method that does not exist";

    [HarmonyPatch(typeof(Weapon), "MethodThatDoesNotExist")]
    private static class BadPatch
    {
        private static bool Prefix() => true;
    }
}
#endif
