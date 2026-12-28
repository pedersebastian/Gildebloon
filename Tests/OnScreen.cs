using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppTMPro;
using UnityEngine;

namespace GildebloonMod;

/// <summary>Where things on a canvas are on the screen, in pixels. CBC has the like for its own tests only.</summary>
internal static class OnScreen
{
    public static bool Inside(Rect inner, Rect outer) =>
        inner.xMin >= outer.xMin - 2 && inner.xMax <= outer.xMax + 2 && inner.yMin >= outer.yMin - 2 && inner.yMax <= outer.yMax + 2;

    public static Rect ScreenRect(RectTransform rect)
    {
        var corners = new Il2CppStructArray<Vector3>(4);
        rect.GetWorldCorners(corners);
        return At(rect, corners[0], corners[2]);
    }

    /// <summary>Where the letters are drawn, without the room round each for its outline and shadow</summary>
    public static Rect InkRect(TMP_Text text)
    {
        var info = text.textInfo;
        var padding = text.GetPaddingForMaterial();
        var (min, max) = (new Vector3(float.MaxValue, float.MaxValue), new Vector3(float.MinValue, float.MinValue));
        for (var i = 0; i < info.characterCount; i++)
        {
            var character = info.characterInfo[i];
            if (!character.isVisible) continue;
            var room = padding * character.scale;
            min = Vector3.Min(min, character.bottomLeft + new Vector3(room, room));
            max = Vector3.Max(max, character.topRight - new Vector3(room, room));
        }
        return min.x > max.x ? Rect.zero : At(text.rectTransform, text.transform.TransformPoint(min), text.transform.TransformPoint(max));
    }

    /// <summary>
    /// What a text shows, without its tags and in the order it is read. The game keeps a right-to-left one reversed, so 40 is 04 in it.
    /// </summary>
    public static string Shown(this TMP_Text text)
    {
        var shown = Plain(text.text);
        return text.isRightToLeftText ? string.Concat(shown.Reverse()) : shown;
    }

    public static bool Shows(this TMP_Text text, string part) => text.Shown().Contains(Plain(part), System.StringComparison.Ordinal);

    public static bool ShowsExactly(this TMP_Text text, string expected) => text.Shown() == Plain(expected);

    private static string Plain(string? text) => System.Text.RegularExpressions.Regex.Replace(text ?? "", "</?[a-z][^<>]*>", "");

    public static Rect At(RectTransform on, Vector3 min, Vector3 max)
    {
        var canvas = on.GetComponentInParent<Canvas>().rootCanvas;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var (a, b) = (RectTransformUtility.WorldToScreenPoint(camera, min), RectTransformUtility.WorldToScreenPoint(camera, max));
        return Rect.MinMaxRect(a.x, a.y, b.x, b.y);
    }
}
