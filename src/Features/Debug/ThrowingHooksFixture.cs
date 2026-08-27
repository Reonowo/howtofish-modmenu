#if DEBUG
using System;
using HowToFish.ModMenu.Core;

namespace HowToFish.ModMenu.Features.Debug;

// deliberately broken: proves per-frame error isolation (log throttle + auto-disable after 3 throwing frames)
public sealed class ThrowingHooksFixture : Feature<ThrowingHooksFixture>
{
    public override string Name => "Throwing Hooks Fixture";
    public override Tab Tab => Tab.Misc;
    public override string Description => "debug fixture: onupdate always throws";

    public override void OnUpdate()
        => throw new InvalidOperationException("fixture: deliberate per-frame failure");
}
#endif
