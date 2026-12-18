using System;
using MotionUtils;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BeatLocator.Menu;

/// <summary>
/// The exported menu buttons contain complete artwork (including modifier
/// icons). All six variants share one fixed rect and never animate hit geometry.
/// </summary>
internal sealed class BeatLeaderButtonVisual : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler,
    IPointerDownHandler, IPointerUpHandler, IButtonHoverFadeTarget
{
    private static readonly Color IdleTextColor = new Color32(143, 168, 185, 255);
    private readonly Image[] _layers = new Image[6];
    private readonly float[] _weights = new float[6];
    private Button _button = null!;
    private ButtonHoverFadeGroup _group = null!;
    private MotionScope _motion = null!;
    private Sprite[] _sprites = Array.Empty<Sprite>();
    private TMP_Text? _selectionLabel;
    private Color _idleTextColor = IdleTextColor;
    private Color _activeTextColor = Color.white;
    private bool _highlightLabelOnHover;
    private bool _selected;
    private bool _hovered;
    private bool _pressed;
    private bool _hoverEnabled = true;
    private int _targetState = -1;

    internal void Initialize(
        Button button,
        Sprite[] sprites,
        ButtonHoverFadeGroup group,
        bool selected = false,
        TMP_Text? selectionLabel = null,
        TMP_Text[]? captions = null,
        Image? rendererTemplate = null,
        bool preservePixelFrame = false,
        Color? idleTextColor = null,
        Color? activeTextColor = null,
        bool highlightLabelOnHover = false)
    {
        if (sprites.Length != 6)
            throw new ArgumentException("Expected off/on default, hover and pressed sprites.", nameof(sprites));

        _button = button;
        _sprites = sprites;
        _group = group;
        _selected = selected;
        _selectionLabel = selectionLabel;
        _idleTextColor = idleTextColor ?? IdleTextColor;
        _activeTextColor = activeTextColor ?? Color.white;
        _highlightLabelOnHover = highlightLabelOnHover;
        _motion = MotionUtils.Motion.For(this);
        var template = rendererTemplate ?? button.targetGraphic as Image ??
                       button.GetComponentInChildren<Image>(true);
        var maximumWidth = 1f;
        foreach (var sprite in sprites)
            maximumWidth = Mathf.Max(maximumWidth, sprite.rect.width);

        for (var index = 0; index < _layers.Length; index++)
        {
            var layerObject = new GameObject(
                $"MenuState-{index}", typeof(RectTransform), typeof(CanvasRenderer));
            layerObject.layer = button.gameObject.layer;
            var rect = (RectTransform)layerObject.transform;
            rect.SetParent(button.transform, false);
            rect.SetSiblingIndex(index);
            rect.anchorMin = Vector2.zero;
            // Speech-off artwork has less transparent right padding than speech-on.
            // Align their left edges and preserve the actual avatar's visual size.
            rect.anchorMax = new Vector2(
                preservePixelFrame ? sprites[index].rect.width / maximumWidth : 1f, 1f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;
            var image = (Image)layerObject.AddComponent(template.GetType());
            image.sprite = sprites[index];
            image.type = Image.Type.Simple;
            image.preserveAspect = false;
            image.material = template.material;
            image.color = Color.white;
            image.raycastTarget = false;
            _layers[index] = image;
        }

        StaticSpriteButtonVisual.Initialize(button, _layers[0]);
        foreach (var layer in _layers) layer.enabled = true;
        if (captions != null)
        {
            foreach (var caption in captions)
            {
                caption.enabled = true;
                caption.raycastTarget = false;
                caption.rectTransform.SetAsLastSibling();
            }
        }
        if (selectionLabel != null)
        {
            selectionLabel.enabled = true;
            selectionLabel.raycastTarget = false;
            selectionLabel.rectTransform.SetAsLastSibling();
        }

        _group.Register(this);
        ChangeState(false);
    }

    internal static Sprite[] LoadStates(string name, bool toggle = false, string folder = "BeatLeader")
    {
        var sprites = new Sprite[6];
        var states = new[] { "default", "hover", "pressed" };
        for (var index = 0; index < sprites.Length; index++)
        {
            var selection = toggle ? (index < 3 ? "_off" : "_on") : string.Empty;
            sprites[index] = RankingSelectViewSupport.LoadSprite(
                $"BeatLocator.Assets.{folder}.{name}{selection}_{states[index % 3]}.png");
        }
        return sprites;
    }

    internal void SetSelected(bool selected)
    {
        _selected = selected;
        ChangeState();
    }

    internal void SetSelectedArtwork(Sprite? sprite)
    {
        for (var index = 3; index < _layers.Length; index++)
            _layers[index].sprite = sprite ? sprite : _sprites[index];
    }

    internal void SetHoverEnabled(bool enabled)
    {
        _hoverEnabled = enabled;
        if (!enabled) _hovered = _pressed = false;
        ChangeState();
    }

    public void OnPointerEnter(PointerEventData eventData) => _group.RequestHover(this);
    public void OnPointerExit(PointerEventData eventData) => _group.ReleaseHover(this);

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left || !HoverEnabled) return;
        _pressed = true;
        ChangeState();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        _pressed = false;
        ChangeState();
    }

    private bool HoverEnabled => _hoverEnabled && _button && _button.interactable;
    bool IButtonHoverFadeTarget.HoverEnabled => HoverEnabled;

    void IButtonHoverFadeTarget.SetHovered(bool hovered)
    {
        _hovered = hovered;
        if (!hovered) _pressed = false;
        ChangeState();
    }

    private void ChangeState(bool animate = true)
    {
        if (!_layers[0]) return;
        var state = (_selected ? 3 : 0) +
                    (HoverEnabled && _pressed ? 2 : HoverEnabled && _hovered ? 1 : 0);
        if (animate && state == _targetState) return;
        _targetState = state;
        _motion.Kill("artwork");
        var starts = (float[])_weights.Clone();
        if (!animate || !isActiveAndEnabled)
        {
            ApplyBlend(starts, state, 1f);
            return;
        }

        _motion.Value("artwork", 0f, 1f,
            progress => ApplyBlend(starts, state, progress),
            new MotionSpec(_pressed ? 0.045f : 0.1f));
    }

    private void ApplyBlend(float[] starts, int state, float progress)
    {
        for (var index = 0; index < _layers.Length; index++)
        {
            _weights[index] = Mathf.Lerp(starts[index], index == state ? 1f : 0f, progress);
            _layers[index].canvasRenderer.SetColor(new Color(1f, 1f, 1f, _weights[index]));
        }
        if (_selectionLabel is not null && _selectionLabel)
        {
            var selectedWeight = _weights[3] + _weights[4] + _weights[5];
            if (_highlightLabelOnHover) selectedWeight += _weights[1] + _weights[2];
            _selectionLabel.canvasRenderer.SetColor(
                Color.Lerp(_idleTextColor, _activeTextColor, selectedWeight));
        }
    }

    private void OnDisable()
    {
        _motion?.Kill("artwork");
        _hovered = _pressed = false;
        if (_layers[0])
        {
            _targetState = _selected ? 3 : 0;
            ApplyBlend(_weights, _targetState, 1f);
        }
    }

    private void OnDestroy()
    {
        if (_group) _group.Unregister(this);
    }
}
