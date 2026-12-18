using System.Collections;
using System.Collections.Generic;
using BeatLocator.Settings;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components.Settings;
using BeatSaberMarkupLanguage.ViewControllers;
using BeatLocator.Dialogue;
using MotionUtils;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace BeatLocator.Menu;

public sealed class BeatSaverSelect : BSMLAutomaticViewController
{
    [UIComponent("root")] private RectTransform _root = null!;
    [UIComponent("npsGroup")] private RectTransform _npsGroup = null!;
    [UIComponent("styleGroup")] private RectTransform _styleGroup = null!;
    [UIComponent("durationGroup")] private RectTransform _durationGroup = null!;
    [UIComponent("njsDropdown")] private DropDownListSetting _njsDropdown = null!;
    [UIComponent("njsButton")] private Button _njsButton = null!;
    [UIComponent("qualityDropdown")] private DropDownListSetting _qualityDropdown = null!;
    [UIComponent("qualityButton")] private Button _qualityButton = null!;
    [UIComponent("standard")] private Button _standard = null!;
    [UIComponent("secret")] private Button _secret = null!;
    [UIComponent("smallStandard")] private Button _smallStandard = null!;
    [UIComponent("smallSecret")] private Button _smallSecret = null!;
    [UIComponent("bot")] private Button _bot = null!;
    [UIComponent("findButton")] private Button _findButton = null!;
    [UIComponent("settings")] private Button _settings = null!;
    [UIComponent("cross")] private Button _cross = null!;
    [UIComponent("speech")] private RectTransform _speech = null!;
    [UIComponent("line")] private TMP_Text _line = null!;

    private int _nps, _style, _duration, _quality, _njs;
    private BeatLocatorFlowCoordinator _flow = null!;
    private PluginConfig _config = null!;
    private RankingSearchPreferences _preferences = null!;
    private BotDialogueService _dialogue = null!;
    private BotDialogueSessionState _session = null!;
    private ButtonHoverFadeGroup _group = null!;
    private BeatLeaderButtonVisual _botVisual = null!;
    private BeatLeaderButtonVisual[] _standardStates = null!, _secretStates = null!;
    private TMP_Text _njsText = null!, _qualityText = null!, _findText = null!;
    private MotionScope _motion = null!;
    private CanvasGroup _bubble = null!;
    private float _expanded;
    private string _visit = "returning";
    private bool _prepared;
    private BeatSaverSearchRequest? _lastRequest;
    public bool SearchInProgress { get; private set; }

    [UIValue("njsChoice")]
    public string NjsChoice
    {
        get => NjsOptions[_njs];
        set
        {
            var index = NjsOptions.IndexOf(value);
            if (index >= 0) _njs = _config.BeatSaverNjsSelection = index;
            if (_njsText) _njsText.text = NjsChoice;
        }
    }
    [UIValue("qualityChoice")]
    public string QualityChoice
    {
        get => QualityOptions[_quality];
        set
        {
            var index = QualityOptions.IndexOf(value);
            if (index >= 0) _quality = _config.BeatSaverQualitySelection = index;
            if (_qualityText) _qualityText.text = QualityChoice;
        }
    }
    [UIValue("njsOptions")] public List<string> NjsOptions { get; } = new List<string>(BeatSaverSearchRequest.NjsLabels);
    [UIValue("qualityOptions")] public List<string> QualityOptions { get; } = new List<string>(BeatSaverSearchRequest.QualityLabels);

    [Inject]
    private void Construct(BeatLocatorFlowCoordinator flow, PluginConfig config,
        RankingSearchPreferences preferences, BotDialogueService dialogue, BotDialogueSessionState session)
    {
        _flow = flow;
        _preferences = preferences;
        _dialogue = dialogue;
        _session = session;
        _config = config;
        var request = new BeatSaverSearchRequest(config.BeatSaverNpsSelection, config.BeatSaverNjsSelection,
            config.BeatSaverStyleSelection, config.BeatSaverDurationSelection,
            config.BeatSaverQualitySelection, config.BeatSaverStandardOnly, config.BeatSaverSecretDifficulty);
        _nps = config.BeatSaverNpsSelection = request.NpsSelection;
        _njs = config.BeatSaverNjsSelection = request.NjsSelection;
        _style = config.BeatSaverStyleSelection = request.StyleSelection;
        _duration = config.BeatSaverDurationSelection = (int)request.Duration;
        _quality = config.BeatSaverQualitySelection = request.QualitySelection;
    }

    internal bool PrepareForFirstPresentation()
    {
        if (_prepared) return false;
        ParseWithFallback();
        return _prepared;
    }

    [UIAction("#post-parse")]
    private void PostParse()
    {
        if (_prepared) return;
        MenuArtwork.Root(_root);
        _motion = MotionUtils.Motion.For(this);
        _group = _root.gameObject.AddComponent<ButtonHoverFadeGroup>();
        Options(_npsGroup, 7.4f, BeatSaverSearchRequest.NpsLabels, _nps,
            i => _nps = _config.BeatSaverNpsSelection = i);
        Options(_styleGroup, -6f, BeatSaverSearchRequest.StyleLabels, _style,
            i => _style = _config.BeatSaverStyleSelection = i);
        Options(_durationGroup, -19.4f, RankingSelectViewSupport.CreateDurations(), _duration,
            i => _duration = _config.BeatSaverDurationSelection = i);
        _njsText = Dropdown(_njsDropdown, _njsButton, -15.75f, NjsChoice);
        _qualityText = Dropdown(_qualityDropdown, _qualityButton, 40.65f, QualityChoice);
        _standardStates = Modifier(_standard, _smallStandard, "two_saber", "compact_two",
            _config.BeatSaverStandardOnly);
        _secretStates = Modifier(_secret, _smallSecret, "secret", "compact_secret",
            _config.BeatSaverSecretDifficulty);
        _botVisual = MenuArtwork.Button(_bot, _group, "BeatLeader", "bot", -64.2f,
            -46.2f, 9.6f, 10f, _preferences.BotSpeechEnabled);
        MenuArtwork.Place(_speech, -8.2f, -46.2f, 71, 11.5f);
        MenuArtwork.Place(_line.transform, 0, 0, 66, 10.4f);
        _line.enableAutoSizing = true;
        _line.fontSize = _line.fontSizeMax = 3.2f;
        _line.fontSizeMin = 2.1f;
        _line.overflowMode = TextOverflowModes.Ellipsis;
        _line.raycastTarget = false;
        _bubble = _speech.gameObject.AddComponent<CanvasGroup>();
        _bubble.blocksRaycasts = false;
        ApplyBotLayout(_preferences.BotSpeechEnabled ? 1f : 0f);

        MenuArtwork.Button(_settings, _group, "BeatSaver", "settings", -64.2f, 7.4f, 6.2f, 6.2f);
        MenuArtwork.Button(_cross, _group, "BeatSaver", "cross", 64.2f, 7.4f, 6.2f, 6.2f);
        MenuArtwork.Button(_findButton, _group, "BeatSaver", "find", 0, -59.15f, 112, 11.15f);
        _findText = MenuArtwork.Caption(_findButton, 0, 0, 94, 10, 8.4f,
            style: FontStyles.Bold | FontStyles.Italic);
        _prepared = true;
        SetSearchInProgress(SearchInProgress);
        RankingSelectViewSupport.ForceLayout(_root);
    }

    private void Options(RectTransform row, float y, IList<string> labels,
        int selected, System.Action<int> save)
    {
        MenuArtwork.Place(row, 16.2f, y, 74.4f, 6.9f);
        var buttons = row.GetComponentsInChildren<Button>(true);
        var visuals = new BeatLeaderButtonVisual[buttons.Length];
        var step = 74.7f / buttons.Length;
        for (var i = 0; i < buttons.Length; i++)
        {
            var index = i;
            var button = buttons[i];
            visuals[i] = MenuArtwork.Button(button, _group, "BeatSaver",
                row == _npsGroup ? "nps" : "segment", (i - (buttons.Length - 1) / 2f) * step,
                0, step - 0.35f, 6.9f, i == selected, option: true);
            MenuArtwork.Caption(button, 0, 0, step - 0.8f, 6.9f, 2.8f,
                style: FontStyles.Italic).text = labels[i];
            button.onClick.AddListener(() =>
            {
                save(index);
                for (var j = 0; j < visuals.Length; j++) visuals[j].SetSelected(j == index);
            });
        }
    }

    private TMP_Text Dropdown(DropDownListSetting setting, Button button, float x, string value)
    {
        // Keep the native modal and its selection binding alive. Only the closed
        // control is replaced. Do not mask the modal with a parent CanvasGroup.
        var dropdown = setting.Dropdown;
        MenuArtwork.Place(dropdown.transform.parent, x, -32.8f, 25.6f, 6.9f);
        MenuArtwork.Place(dropdown.transform, 0, 0, 25.6f, 6.9f);
        foreach (var graphic in dropdown.transform.parent.GetComponentsInChildren<Graphic>(true))
        {
            if (graphic.GetComponentInParent<HMUI.ModalViewBase>(true)) continue;
            graphic.enabled = false;
            graphic.raycastTarget = false;
        }
        MenuArtwork.Button(button, _group, "BeatSaver", "dropdown", x, -32.8f, 25.6f, 6.9f);
        button.onClick.AddListener(() => dropdown.Show(true));
        var text = MenuArtwork.Caption(button, -2f, 0, 20, 6.9f, 2.8f, style: FontStyles.Italic);
        text.text = value;
        return text;
    }

    private BeatLeaderButtonVisual[] Modifier(Button full, Button compact,
        string name, string smallName, bool selected)
    {
        var wide = MenuArtwork.Button(full, _group, "BeatSaver", name,
            full == _standard ? -28.2f : 28.2f, -46.2f, 55.6f, 12.5f, selected);
        MenuArtwork.Caption(full, 8f, 2f, 34f, 4.5f, 3.15f, left: true);
        MenuArtwork.Caption(full, 8f, -2f, 34f, 4f, 2.45f, 1, left: true);
        var small = MenuArtwork.Button(compact, _group, "BeatSaver", smallName,
            full == _standard ? 35.5f : 49.7f, -46.2f, 12.6f, 12.5f, selected);
        if (!full.GetComponent<CanvasGroup>()) full.gameObject.AddComponent<CanvasGroup>();
        if (!compact.GetComponent<CanvasGroup>()) compact.gameObject.AddComponent<CanvasGroup>();
        return new[] { wide, small };
    }

    [UIAction("toggleStandard")]
    private void ToggleStandard()
    {
        _config.BeatSaverStandardOnly = !_config.BeatSaverStandardOnly;
        foreach (var state in _standardStates) state.SetSelected(_config.BeatSaverStandardOnly);
    }

    [UIAction("toggleSecret")]
    private void ToggleSecret()
    {
        _config.BeatSaverSecretDifficulty = !_config.BeatSaverSecretDifficulty;
        foreach (var state in _secretStates) state.SetSelected(_config.BeatSaverSecretDifficulty);
    }

    [UIAction("toggleBot")]
    private void ToggleBot()
    {
        var show = !_preferences.BotSpeechEnabled;
        _preferences.BotSpeechEnabled = show;
        _botVisual.SetSelected(show);
        if (show) Speak();
        else _motion.Kill("speech");
        _motion.Value("bot", _expanded, show ? 1f : 0f, ApplyBotLayout, new MotionSpec(0.3f));
    }

    private void ApplyBotLayout(float amount)
    {
        _expanded = amount;
        ((RectTransform)_bot.transform).anchoredPosition =
            new Vector2(Mathf.Lerp(-64.2f, -50.7f, amount), -46.2f);
        _bubble.alpha = Mathf.Clamp01(2f * amount - 1f);
        Fade(_standard, 1 - amount);
        Fade(_secret, 1 - amount);
        Fade(_smallStandard, amount);
        Fade(_smallSecret, amount);
    }

    private static void Fade(Button button, float amount)
    {
        var group = button.GetComponent<CanvasGroup>();
        group.alpha = Mathf.Clamp01(2f * amount - 0.5f);
        group.blocksRaycasts = group.interactable = amount > 0.5f;
    }

    private void Speak()
    {
        var context = new BotDialogueContext
        {
            Event = BotDialogueEvents.SettingsOpened, Provider = "beatsaver",
            Visit = _visit, PreviousOutcome = _session.PreviousOutcome
        };
        _motion.Kill("speech");
        _line.text = _dialogue.TrySelect(context, out var line) && line != null
            ? line.Text : "How intense should it be?";
        _line.maxVisibleCharacters = int.MaxValue;
        _line.ForceMeshUpdate(true, true);
        _motion.RevealText("speech", _line,
            TextRevealSpec.Typewriter(Mathf.Clamp(_line.text.Length * 0.025f, 1.1f, 3.2f)));
    }

    [UIAction("findPressed")]
    private void FindPressed()
    {
        if (SearchInProgress)
        {
            _flow.CancelLoading();
            return;
        }
        _lastRequest = new BeatSaverSearchRequest(_nps, _njs, _style, _duration, _quality,
            _config.BeatSaverStandardOnly, _config.BeatSaverSecretDifficulty);
        StartSearch(_lastRequest);
    }

    internal void RepeatLastSearch()
    {
        if (SearchInProgress) return;
        if (_lastRequest == null) FindPressed();
        else StartSearch(_lastRequest);
    }

    private void StartSearch(BeatSaverSearchRequest request)
    {
        SetSearchInProgress(true);
        _flow.FindBeatSaverMapAsync(request);
    }

    internal void SetSearchInProgress(bool active)
    {
        SearchInProgress = active;
        if (!_prepared) return;
        foreach (var button in _root.GetComponentsInChildren<Button>(true))
            if (button.GetComponent<BeatLeaderButtonVisual>()) button.interactable = !active;
        _findButton.interactable = true;
        _findText.text = active ? "CANCEL" : "FIND SOME MAPS!";
        _njsDropdown.Interactable = _qualityDropdown.Interactable = !active;
    }

    [UIAction("exitPressed")] private void ExitPressed() => _flow.ShowSelect();
    [UIAction("gameplay-settings")] private void GameplaySettingsPressed() => _flow.ToggleGameplaySettings();

    protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
    {
        base.DidActivate(firstActivation && !_prepared, addedToHierarchy, screenSystemEnabling);
        MenuArtwork.Root(_root);
        _visit = _session.RegisterSettingsVisit();
        _botVisual.SetSelected(_preferences.BotSpeechEnabled);
        ApplyBotLayout(_preferences.BotSpeechEnabled ? 1f : 0f);
        if (_preferences.BotSpeechEnabled) Speak();
        SetSearchInProgress(SearchInProgress);
        RankingSelectViewSupport.ForceLayout(_root);
        StartCoroutine(RebuildNextFrame());
    }

    private IEnumerator RebuildNextFrame()
    {
        yield return null;
        RankingSelectViewSupport.ForceLayout(_root);
    }

    protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling)
    {
        _motion?.Kill("speech");
        _motion?.Kill("bot");
        base.DidDeactivate(removedFromHierarchy, screenSystemDisabling);
    }
}
