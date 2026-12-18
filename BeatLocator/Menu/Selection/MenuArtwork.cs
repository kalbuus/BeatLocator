using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BeatLocator.Menu;

internal static class MenuArtwork
{
    internal static void Root(RectTransform root) => Place(root, 0, 25.8f, 112, 136);

    internal static void Place(Transform transform, float x, float y, float width, float height)
    {
        var rect = (RectTransform)transform;
        foreach (var group in rect.GetComponents<LayoutGroup>()) group.enabled = false;
        foreach (var fitter in rect.GetComponents<ContentSizeFitter>()) fitter.enabled = false;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
        rect.localScale = Vector3.one;
    }

    internal static BeatLeaderButtonVisual Button(Button button, ButtonHoverFadeGroup group,
        string folder, string name, float x, float y, float width, float height,
        bool? selected = null, bool option = false)
    {
        Place(button.transform, x, y, width, height);
        var captions = button.GetComponentsInChildren<TMP_Text>(true)
            .Where(t => !string.IsNullOrWhiteSpace(t.text)).ToArray();
        foreach (var caption in captions) caption.rectTransform.SetParent(button.transform, false);
        var visual = button.gameObject.AddComponent<BeatLeaderButtonVisual>();
        visual.Initialize(button, BeatLeaderButtonVisual.LoadStates(name, selected.HasValue, folder),
            group, selected ?? false, selectionLabel: option ? captions[0] : null,
            captions: captions, preservePixelFrame: name == "bot");
        return visual;
    }

    internal static TMP_Text Caption(Button button, float x, float y, float width, float height,
        float size, int index = 0, bool left = false, FontStyles style = FontStyles.Normal)
    {
        var caption = button.GetComponentsInChildren<TMP_Text>(true)
            .Where(t => !string.IsNullOrWhiteSpace(t.text)).ElementAt(index);
        Place(caption.transform, x, y, width, height);
        caption.fontSize = caption.fontSizeMax = size;
        caption.fontSizeMin = size * 0.78f;
        caption.enableAutoSizing = true;
        caption.fontStyle = style;
        caption.enableWordWrapping = false;
        caption.alignment = left ? TextAlignmentOptions.Left : TextAlignmentOptions.Center;
        caption.margin = Vector4.zero;
        return caption;
    }
}
