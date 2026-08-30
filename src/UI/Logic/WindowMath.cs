using UnityEngine;

namespace HowToFish.ModMenu.UI.Logic;

// window rect arithmetic, kept out of the renderer so the resize and clamp rules are testable.
// screen dimensions are arguments rather than screen.width/height reads: screen is engine-runtime
// state and the quarantine forbids it
public static class WindowMath
{
    // shrinks as well as moves, unlike the pre-rework clamp: the size is persisted now, so a
    // resolution drop between sessions can load a window larger than the display
    public static Rect ClampToScreen(Rect rect, float screenW, float screenH)
    {
        rect.width = Mathf.Min(rect.width, Mathf.Max(0f, screenW));
        rect.height = Mathf.Min(rect.height, Mathf.Max(0f, screenH));
        rect.x = Mathf.Clamp(rect.x, 0f, Mathf.Max(0f, screenW - rect.width));
        rect.y = Mathf.Clamp(rect.y, 0f, Mathf.Max(0f, screenH - rect.height));
        return rect;
    }

    // the grip is bottom-right, so the position is fixed and only the size moves. the minimum is
    // an argument rather than a constant because it scales with the ui: at scale 1.75 the fixed
    // columns alone total the unscaled 560, which would leave a slider zero track width
    public static Rect Resize(Rect rect, Vector2 delta, float minW, float minH, float screenW, float screenH)
    {
        // max before min: when the two conflict the minimum wins, because an overhanging window is
        // recoverable by dragging and a zero-width slider track is not
        var maxW = Mathf.Max(minW, screenW - rect.x);
        var maxH = Mathf.Max(minH, screenH - rect.y);
        rect.width = Mathf.Clamp(rect.width + delta.x, minW, maxW);
        rect.height = Mathf.Clamp(rect.height + delta.y, minH, maxH);
        return rect;
    }
}
