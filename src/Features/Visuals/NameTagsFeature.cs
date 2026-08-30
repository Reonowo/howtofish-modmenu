using HowToFish.ModMenu.Aim;
using HowToFish.ModMenu.Core;
using HowToFish.ModMenu.Core.Services;
using HowToFish.ModMenu.Core.Settings;
using HowToFish.ModMenu.UI;
using UnityEngine;

namespace HowToFish.ModMenu.Features.Visuals;

public sealed class NameTagsFeature : Feature<NameTagsFeature>
{
    public override string Name => "Name Tags";
    public override Tab Tab => Tab.Visuals;
    public override string Description => "draws names over remote players";
    public override MenuIcon Icon => MenuIcon.Tag;

    private readonly Setting<Color> _color;
    private readonly Setting<float> _maxDistance;

    public NameTagsFeature()
    {
        _color = ColorSetting("TagColor", new Color(0.35f, 0.7f, 1f), "name tag color");
        _maxDistance = Slider("MaxDistance", 200f, 25f, 400f, "hide tags beyond this distance");
    }

    public override void OnWorldGUI()
    {
        foreach (var info in PlayerCache.Remote)
        {
            // a despawn between update and ongui leaves a fake-null transform playercache has not pruned yet
            if (info.IsDead || info.Transform == null || info.Distance > _maxDistance.Value)
                continue;
            // the transform is the capsule centre, so the tag hangs where the game hangs its own
            var anchor = info.Transform.position + Vector3.up * PlayerHitbox.NameTagOffset;
            if (!GameContext.WorldToScreen(anchor, out var screen))
                continue;
            Draw.Label(screen, $"{info.Name} [{Mathf.RoundToInt(info.Distance)}m]", _color.Value);
        }
    }
}
