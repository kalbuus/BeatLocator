using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.ViewControllers;
using BeatLocator.Dialogue;
using BeatLocator.Settings;
using MotionUtils;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace BeatLocator.Menu;

public sealed class ScoreSaberSelect : BSMLAutomaticViewController
{
    private static TMP_FontAsset? _referenceFont;
    private static bool _referenceFontAttempted;
    private const float BotSpeechLargeFontSize = 3.2f;
    private const float BotSpeechTwoLineFontSize = 2.7f;
    private const float BotSpeechMinimumFontSize = 2.2f;
    private const float BotSpeechFontStep = 0.1f;
    private const float BotSpeechWidthSafetyFactor = 0.78f;
    private const float BotLayoutDuration = 0.3f;
    private float _botCollapseAmount;
    private CanvasGroup? _speechBackgroundGroup;
    private CanvasGroup? _speechTextGroup;
    private static readonly Color ScoreSaberAccent =
        new Color32(234, 189, 1, 255);

    [UIComponent("scoresaber-menu-root")]
    private readonly RectTransform _menuRoot = null!;
    [UIComponent("header-row")]
    private readonly RectTransform _headerRow = null!;
    [UIComponent("scoresaber-provider-logo")]
    private readonly Image _scoreSaberProviderLogo = null!;
    [UIComponent("beatlocator-logo")]
    private readonly Image _beatLocatorLogo = null!;
    [UIComponent("exit-button")]
    private readonly Button _exitButton = null!;
    [UIComponent("exit-artwork")]
    private readonly Image _exitArtwork = null!;

    [UIComponent("difficulty-row")]
    private readonly RectTransform _difficultyRow = null!;
    [UIComponent("duration-row")]
    private readonly RectTransform _durationRow = null!;
    [UIComponent("played-row")]
    private readonly RectTransform _playedRow = null!;
    [UIComponent("difficulty-row-background")]
    private readonly Image _difficultyRowBackground = null!;
    [UIComponent("duration-row-background")]
    private readonly Image _durationRowBackground = null!;
    [UIComponent("played-row-background")]
    private readonly Image _playedRowBackground = null!;
    [UIComponent("difficulty-icon")]
    private readonly Image _difficultyIcon = null!;
    [UIComponent("duration-icon")]
    private readonly Image _durationIcon = null!;
    [UIComponent("played-icon")]
    private readonly Image _playedIcon = null!;
    [UIComponent("difficulty-label")]
    private readonly TMP_Text _difficultyLabel = null!;
    [UIComponent("duration-label")]
    private readonly TMP_Text _durationLabel = null!;
    [UIComponent("played-label")]
    private readonly TMP_Text _playedLabel = null!;
    [UIComponent("difficulty-options")]
    private readonly RectTransform _difficultyOptions = null!;
    [UIComponent("duration-options")]
    private readonly RectTransform _durationOptions = null!;
    [UIComponent("played-options")]
    private readonly RectTransform _playedOptions = null!;

    [UIComponent("modifier-options")]
    private readonly RectTransform _modifierOptions = null!;
    [UIComponent("two-saber-modifier-button")]
    private readonly Button _twoSaberModifierButton = null!;
    [UIComponent("secret-modifier-button")]
    private readonly Button _secretModifierButton = null!;
    [UIComponent("two-saber-modifier-icon")]
    private readonly Image _twoSaberModifierIcon = null!;
    [UIComponent("secret-modifier-icon")]
    private readonly Image _secretModifierIcon = null!;
    [UIComponent("two-saber-modifier-title")]
    private readonly TMP_Text _twoSaberModifierTitle = null!;
    [UIComponent("secret-modifier-title")]
    private readonly TMP_Text _secretModifierTitle = null!;
    [UIComponent("two-saber-modifier-description")]
    private readonly TMP_Text _twoSaberModifierDescription = null!;
    [UIComponent("secret-modifier-description")]
    private readonly TMP_Text _secretModifierDescription = null!;

    [UIComponent("bot-speech-row")]
    private readonly RectTransform _botSpeechRow = null!;
    [UIComponent("bot-button")]
    private readonly Button _botButton = null!;
    [UIComponent("bot-artwork")]
    private readonly Image _botArtwork = null!;
    [UIComponent("bot-speech-background")]
    private readonly Image _botSpeechBackground = null!;
    [UIComponent("bot-speech-text")]
    private readonly TMP_Text _botSpeechText = null!;
    [UIComponent("gameplay-settings-button")]
    private Button _gameplaySettingsButton = null!;

    [UIComponent("find-button")]
    private readonly Button _findButton = null!;
    [UIComponent("find-artwork")]
    private readonly Image _findArtwork = null!;
    [UIComponent("find-label")]
    private readonly TMP_Text _findLabel = null!;

    private BeatLocatorFlowCoordinator _flowCoordinator = null!;
    private RankingSearchPreferences _preferences = null!;
    private BotDialogueService _botDialogueService = null!;
    private BotDialogueSessionState _botDialogueSessionState = null!;
    private int _selectedDifficulty;
    private int _selectedPlayedFilter;
    private int _selectedDuration;
    private bool _twoSaberEnabled;
    private bool _secretEnabled;
    private bool _botSpeechEnabled;
    private bool _searchInProgress;
    private bool _visualsInitialized;
    private bool _hasBotDialogueForCurrentVisit;
    private string _botDialogueVisit = "returning";
    private MotionScope? _motion;
    private BeatLeaderButtonVisual[] _difficultyVisuals =
        Array.Empty<BeatLeaderButtonVisual>();
    private BeatLeaderButtonVisual[] _playedVisuals =
        Array.Empty<BeatLeaderButtonVisual>();
    private BeatLeaderButtonVisual[] _durationVisuals =
        Array.Empty<BeatLeaderButtonVisual>();
    private AdaptiveModifierButtonLayout? _modifierLayout;
    private ButtonHoverFadeGroup? _hoverFadeGroup;
    private BeatLeaderButtonVisual? _findHoverVisual;
    private BeatLeaderButtonVisual? _botVisual;
    private BeatLeaderButtonVisual? _twoSaberModifierVisual;
    private BeatLeaderButtonVisual? _secretModifierVisual;

    [UIValue("difficulties")]
    public List<string> DifficultiesList { get; set; } =
        RankingSelectViewSupport.CreateDifficulties();

    [UIValue("playedFilters")]
    public List<string> PlayedFiltersList { get; set; } = new List<string>
    {
        "Any",
        "Played",
        "New"
    };

    [UIValue("durations")]
    public List<string> DurationsList { get; set; } =
        RankingSelectViewSupport.CreateDurations();

    [Inject]
    private void Construct(
        BeatLocatorFlowCoordinator flowCoordinator,
        RankingSearchPreferences preferences,
        BotDialogueService botDialogueService,
        BotDialogueSessionState botDialogueSessionState)
    {
        _flowCoordinator = flowCoordinator;
        _preferences = preferences;
        _botDialogueService = botDialogueService;
        _botDialogueSessionState = botDialogueSessionState;
        _selectedDifficulty = RankingSelectViewSupport.NormalizeSelection(
            preferences.DifficultySelection,
            DifficultiesList.Count);
        _selectedPlayedFilter = RankingSelectViewSupport.NormalizeSelection(
            (int)preferences.ScoreSaberPlayedSelection,
            PlayedFiltersList.Count);
        _selectedDuration = RankingSelectViewSupport.NormalizeSelection(
            (int)preferences.DurationSelection,
            DurationsList.Count);
        _twoSaberEnabled = preferences.TwoSaberEnabled;
        _secretEnabled = preferences.SecretDifficultyEnabled;
        _botSpeechEnabled = preferences.BotSpeechEnabled;
        _botCollapseAmount = _botSpeechEnabled ? 0f : 1f;
        PersistSelections();
    }

    [UIAction("#post-parse")]
    private void PostParse()
    {
        if (_visualsInitialized)
        {
            return;
        }

        LayoutMenu();
        ApplyReferenceTypography();
        TintProviderArtwork();
        _hoverFadeGroup = _menuRoot.gameObject.AddComponent<ButtonHoverFadeGroup>();
        var segmentSprites = LoadButtonStates("segment_button", true);
        var rowBackgroundSprite = RankingSelectViewSupport.LoadSprite(
            "BeatLocator.Assets.ScoreSaber.row_background.png");

        _exitButton.gameObject.AddComponent<BeatLeaderButtonVisual>().Initialize(
            _exitButton, LoadButtonStates("close"), _hoverFadeGroup,
            rendererTemplate: _exitArtwork);
        _gameplaySettingsButton.gameObject.AddComponent<BeatLeaderButtonVisual>().Initialize(
            _gameplaySettingsButton, LoadButtonStates("settings"), _hoverFadeGroup);

        _botVisual = _botButton.gameObject.AddComponent<BeatLeaderButtonVisual>();
        _botVisual.Initialize(_botButton, LoadButtonStates("botlocator", true, "speech"),
            _hoverFadeGroup, _botSpeechEnabled, rendererTemplate: _botArtwork);
        _botSpeechBackground.sprite = RankingSelectViewSupport.LoadSprite(
            "BeatLocator.Assets.ScoreSaber.speech_bubble.png");
        _botSpeechBackground.type = Image.Type.Simple;
        _botSpeechBackground.color = Color.white;
        _botSpeechBackground.raycastTarget = false;
        _botSpeechText.raycastTarget = false;

        _findHoverVisual = _findButton.gameObject.AddComponent<BeatLeaderButtonVisual>();
        _findHoverVisual.Initialize(_findButton, LoadButtonStates("find_some_maps"),
            _hoverFadeGroup, selectionLabel: _findLabel, rendererTemplate: _findArtwork,
            idleTextColor: Color.white, activeTextColor: new Color32(9, 33, 45, 255),
            highlightLabelOnHover: true);
        _findButton.interactable = !_searchInProgress;
        _findHoverVisual.SetHoverEnabled(!_searchInProgress);

        InitializeRowBackground(_difficultyRowBackground, rowBackgroundSprite);
        InitializeRowBackground(_durationRowBackground, rowBackgroundSprite);
        InitializeRowBackground(_playedRowBackground, rowBackgroundSprite);
        _difficultyVisuals = InitializeOptionGroup(_difficultyOptions,
            _selectedDifficulty, OnDifficultySelected, segmentSprites, _hoverFadeGroup);
        _durationVisuals = InitializeOptionGroup(_durationOptions,
            _selectedDuration, OnDurationSelected, segmentSprites, _hoverFadeGroup);
        _playedVisuals = InitializeOptionGroup(_playedOptions,
            _selectedPlayedFilter, OnPlayedFilterSelected,
            LoadButtonStates("played_filter", true), _hoverFadeGroup);
        _twoSaberModifierVisual = InitializeModifier(_twoSaberModifierButton,
            _twoSaberModifierTitle, _twoSaberModifierDescription,
            LoadButtonStates("two_saber_only", true), _hoverFadeGroup, _twoSaberEnabled);
        _secretModifierVisual = InitializeModifier(_secretModifierButton,
            _secretModifierTitle, _secretModifierDescription,
            LoadButtonStates("secret_difficulty", true), _hoverFadeGroup, _secretEnabled);

        _modifierLayout = _modifierOptions.gameObject
            .AddComponent<AdaptiveModifierButtonLayout>();
        _modifierLayout.Initialize(_modifierOptions, 0.65f, 12.5f);
        _speechBackgroundGroup = _botSpeechBackground.gameObject.AddComponent<CanvasGroup>();
        _speechTextGroup = _botSpeechText.gameObject.AddComponent<CanvasGroup>();
        ApplyBotLayout(_botCollapseAmount);
        _visualsInitialized = true;
    }

    private void OnDifficultySelected(int index)
    {
        _selectedDifficulty = RankingSelectViewSupport.NormalizeSelection(
            index,
            DifficultiesList.Count);
        _preferences.DifficultySelection = _selectedDifficulty;
        ApplySelection(_difficultyVisuals, _selectedDifficulty);
    }

    private void OnPlayedFilterSelected(int index)
    {
        _selectedPlayedFilter = RankingSelectViewSupport.NormalizeSelection(
            index,
            PlayedFiltersList.Count);
        _preferences.ScoreSaberPlayedSelection =
            (ScoreSaberPlayedFilter)_selectedPlayedFilter;
        ApplySelection(_playedVisuals, _selectedPlayedFilter);
    }

    private void OnDurationSelected(int index)
    {
        _selectedDuration = RankingSelectViewSupport.NormalizeSelection(
            index,
            DurationsList.Count);
        _preferences.DurationSelection = (SongDurationFilter)_selectedDuration;
        ApplySelection(_durationVisuals, _selectedDuration);
    }

    [UIAction("toggleTwoSaber")]
    private void OnToggleTwoSaber()
    {
        _twoSaberEnabled = !_twoSaberEnabled;
        _preferences.TwoSaberEnabled = _twoSaberEnabled;
        _twoSaberModifierVisual?.SetSelected(_twoSaberEnabled);
    }

    [UIAction("toggleSecretDifficulty")]
    private void OnToggleSecretDifficulty()
    {
        _secretEnabled = !_secretEnabled;
        _preferences.SecretDifficultyEnabled = _secretEnabled;
        _secretModifierVisual?.SetSelected(_secretEnabled);
    }

    [UIAction("toggleBotSpeech")]
    private void OnToggleBotSpeech()
    {
        _botSpeechEnabled = !_botSpeechEnabled;
        _preferences.BotSpeechEnabled = _botSpeechEnabled;
        _botVisual?.SetSelected(_botSpeechEnabled);
        if (_botSpeechEnabled)
        {
            if (_hasBotDialogueForCurrentVisit)
            {
                ApplyBotSpeechVisibility(true);
            }
            else
            {
                ShowBotDialogue(BotDialogueEvents.SettingsOpened);
            }
        }
        else
        {
            _motion?.Kill("bot-speech-typing");
        }
        AnimateBotLayout();
    }

    private void AnimateBotLayout()
    {
        _motion ??= MotionUtils.Motion.For(this);
        _motion.Value("bot-layout", _botCollapseAmount, _botSpeechEnabled ? 0f : 1f,
            ApplyBotLayout, new MotionSpec(BotLayoutDuration));
    }

    private void ApplyBotLayout(float collapseAmount)
    {
        _botCollapseAmount = collapseAmount;
        // The whole controls move, including their raycast targets. The disabled
        // avatar stays just left of Find so the user can turn speech back on.
        ((RectTransform)_botButton.transform).anchoredPosition = new Vector2(
            Mathf.Lerp(-47.3f, -63f, collapseAmount), 0.4f);
        ((RectTransform)_findButton.transform).anchoredPosition = new Vector2(
            0f, Mathf.Lerp(-57.4f, -46.8f, collapseAmount));
        if (_speechBackgroundGroup is not null && _speechBackgroundGroup)
            _speechBackgroundGroup.alpha = 1f - collapseAmount;
        if (_speechTextGroup is not null && _speechTextGroup)
            _speechTextGroup.alpha = 1f - collapseAmount;
    }

    [UIAction("findPressed")]
    private void OnFindPressed()
    {
        if (_searchInProgress)
        {
            return;
        }

        SetSearchInProgress(true);
        _flowCoordinator.FindScoreSaberMapAsync(
            (ScoreSaberPlayedFilter)_selectedPlayedFilter,
            RankingSelectViewSupport.StarBuffer,
            _twoSaberEnabled,
            _secretEnabled,
            _selectedDifficulty,
            (SongDurationFilter)_selectedDuration,
            RankingSelectViewSupport.MapCount);
    }

    internal void RepeatLastSearch()
    {
        OnFindPressed();
    }

    [UIAction("exitPressed")]
    private void OnExitPressed()
    {
        _flowCoordinator.ShowSelect();
    }

    internal bool PrepareForFirstPresentation()
    {
        if (_visualsInitialized) return false;

        ParseWithFallback();
        return _visualsInitialized;
    }

    protected override void DidActivate(
        bool firstActivation,
        bool addedToHierarchy,
        bool screenSystemEnabling)
    {
        base.DidActivate(
            firstActivation && !_visualsInitialized,
            addedToHierarchy,
            screenSystemEnabling);
        _motion?.Kill("bot-layout");
        _botCollapseAmount = _preferences.BotSpeechEnabled ? 0f : 1f;
        LayoutMenu();
        SyncSelections();
        _botDialogueVisit = _botDialogueSessionState.RegisterSettingsVisit();
        _hasBotDialogueForCurrentVisit = false;
        if (_botSpeechEnabled)
        {
            ShowBotDialogue(BotDialogueEvents.SettingsOpened);
        }
        else
        {
            ApplyBotSpeechVisibility(false);
        }

        ForceMenuLayoutRebuild();
        StartCoroutine(RebuildMenuLayoutNextFrame());
    }

    protected override void DidDeactivate(
        bool removedFromHierarchy,
        bool screenSystemDisabling)
    {
        _motion?.Kill("bot-speech-typing");
        _motion?.Kill("bot-layout");
        base.DidDeactivate(removedFromHierarchy, screenSystemDisabling);
    }

    private void SyncSelections()
    {
        _selectedDifficulty = RankingSelectViewSupport.NormalizeSelection(
            _preferences.DifficultySelection,
            DifficultiesList.Count);
        _selectedPlayedFilter = RankingSelectViewSupport.NormalizeSelection(
            (int)_preferences.ScoreSaberPlayedSelection,
            PlayedFiltersList.Count);
        _selectedDuration = RankingSelectViewSupport.NormalizeSelection(
            (int)_preferences.DurationSelection,
            DurationsList.Count);
        _twoSaberEnabled = _preferences.TwoSaberEnabled;
        _secretEnabled = _preferences.SecretDifficultyEnabled;
        _botSpeechEnabled = _preferences.BotSpeechEnabled;

        ApplySelection(_difficultyVisuals, _selectedDifficulty);
        ApplySelection(_playedVisuals, _selectedPlayedFilter);
        ApplySelection(_durationVisuals, _selectedDuration);
        _twoSaberModifierVisual?.SetSelected(_twoSaberEnabled);
        _secretModifierVisual?.SetSelected(_secretEnabled);
    }

    private void PersistSelections()
    {
        _preferences.DifficultySelection = _selectedDifficulty;
        _preferences.ScoreSaberPlayedSelection =
            (ScoreSaberPlayedFilter)_selectedPlayedFilter;
        _preferences.DurationSelection = (SongDurationFilter)_selectedDuration;
    }

    internal void SetSearchInProgress(bool searchInProgress)
    {
        _searchInProgress = searchInProgress;
        NotifyPropertyChanged(nameof(SearchInProgress));
        if (_findButton)
        {
            _findButton.interactable = !searchInProgress;
            _findHoverVisual?.SetHoverEnabled(!searchInProgress);
        }
    }

    [UIValue("searchInProgress")]
    public bool SearchInProgress => _searchInProgress;

    [UIAction("gameplay-settings")]
    private void GameplaySettingsPressed()
    {
        _flowCoordinator.ToggleGameplaySettings();
    }

    [UIAction("cancel-loading")]
    private void CancelLoadingPressed()
    {
        _flowCoordinator.CancelLoading();
    }

    internal void ShowSearchFailureDialogue(string eventId)
    {
        ShowBotDialogue(eventId);
    }

    private void SetBotSpeech(string speech, bool animate = true)
    {
        if (!_visualsInitialized || !_botSpeechText)
        {
            return;
        }

        _motion ??= MotionUtils.Motion.For(this);
        _motion.Kill("bot-speech-typing");
        var normalizedSpeech = speech ?? string.Empty;
        _botSpeechText.maxVisibleCharacters = int.MaxValue;
        var preparedSpeech = PrepareBotSpeechLayout(normalizedSpeech);
        _botSpeechText.text = preparedSpeech;
        _botSpeechText.ForceMeshUpdate(true, true);
        Plugin.Log.Debug(
            $"[ScoreSaber Bot Speech] chars={normalizedSpeech.Length}, " +
            $"lines={(preparedSpeech.Contains("\n") ? 2 : 1)}, " +
            $"font={_botSpeechText.fontSize:0.00}.");
        if (!animate || normalizedSpeech.Length == 0)
        {
            return;
        }

        var duration = Mathf.Clamp(
            normalizedSpeech.Length * 0.025f,
            1.1f,
            3.2f);
        _motion.RevealText(
            "bot-speech-typing",
            _botSpeechText,
            TextRevealSpec.Typewriter(duration));
    }

    private string PrepareBotSpeechLayout(string speech)
    {
        _botSpeechText.enableAutoSizing = false;
        _botSpeechText.enableWordWrapping = false;
        _botSpeechText.overflowMode = TextOverflowModes.Overflow;
        _botSpeechText.alignment = TextAlignmentOptions.MidlineLeft;

        var availableWidth = Mathf.Max(
            1f,
            _botSpeechText.rectTransform.rect.width *
            BotSpeechWidthSafetyFactor);
        _botSpeechText.fontSize = BotSpeechLargeFontSize;
        if (MeasureBotSpeechLine(speech) <= availableWidth)
        {
            return speech;
        }

        var words = speech.Split(
            new[] { ' ' },
            StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2)
        {
            _botSpeechText.fontSize = BotSpeechMinimumFontSize;
            return speech;
        }

        var fallbackBreak = 1;
        var fallbackScore = float.MaxValue;
        for (var fontStep = 0;
             BotSpeechTwoLineFontSize - fontStep * BotSpeechFontStep >=
             BotSpeechMinimumFontSize - 0.001f;
             fontStep++)
        {
            var fontSize = BotSpeechTwoLineFontSize -
                           fontStep * BotSpeechFontStep;
            _botSpeechText.fontSize = fontSize;
            var bestBreak = -1;
            var bestFirstLineWidth = -1f;

            for (var breakIndex = 1;
                 breakIndex < words.Length;
                 breakIndex++)
            {
                var firstLine = string.Join(" ", words, 0, breakIndex);
                var secondLine = string.Join(
                    " ",
                    words,
                    breakIndex,
                    words.Length - breakIndex);
                var firstWidth = MeasureBotSpeechLine(firstLine);
                var secondWidth = MeasureBotSpeechLine(secondLine);
                var widestLine = Mathf.Max(firstWidth, secondWidth);

                if (fontSize <= BotSpeechMinimumFontSize + 0.001f)
                {
                    var overflow =
                        Mathf.Max(0f, firstWidth - availableWidth) +
                        Mathf.Max(0f, secondWidth - availableWidth);
                    var fallbackCandidateScore = overflow * 1000f +
                                                 Mathf.Abs(
                                                     availableWidth -
                                                     firstWidth);
                    if (fallbackCandidateScore < fallbackScore)
                    {
                        fallbackScore = fallbackCandidateScore;
                        fallbackBreak = breakIndex;
                    }
                }

                if (widestLine <= availableWidth &&
                    firstWidth > bestFirstLineWidth)
                {
                    bestFirstLineWidth = firstWidth;
                    bestBreak = breakIndex;
                }
            }

            if (bestBreak >= 0)
            {
                return JoinBotSpeechLines(words, bestBreak);
            }
        }

        _botSpeechText.fontSize = BotSpeechMinimumFontSize;
        return JoinBotSpeechLines(words, fallbackBreak);
    }

    private float MeasureBotSpeechLine(string line)
    {
        return _botSpeechText.GetPreferredValues(line).x;
    }

    private static string JoinBotSpeechLines(string[] words, int breakIndex)
    {
        return string.Join(" ", words, 0, breakIndex) + "\n" +
               string.Join(
                   " ",
                   words,
                   breakIndex,
                   words.Length - breakIndex);
    }

    private void ShowBotDialogue(string eventId)
    {
        if (!_visualsInitialized || !_botSpeechEnabled)
        {
            return;
        }

        var context = new BotDialogueContext
        {
            Event = eventId,
            Provider = "scoresaber",
            Visit = _botDialogueVisit,
            PreviousOutcome = _botDialogueSessionState.PreviousOutcome,
        };
        if (!_botDialogueService.TrySelect(context, out var presentation) ||
            presentation == null)
        {
            _motion?.Kill("bot-speech-typing");
            SetBotSpeech(string.Empty, false);
            _hasBotDialogueForCurrentVisit = false;
            ApplyBotSpeechVisibility(false);
            return;
        }

        _hasBotDialogueForCurrentVisit = true;
        ApplyBotSpeechVisibility(true);
        SetBotSpeech(presentation.Text);
    }

    private void ApplyBotSpeechVisibility(bool visible)
    {
        if (!_visualsInitialized)
        {
            return;
        }

        _botVisual?.SetSelected(_botSpeechEnabled);
        _botSpeechBackground.gameObject.SetActive(visible);
        _botSpeechText.gameObject.SetActive(visible);
        ApplyBotLayout(_botCollapseAmount);
    }

    private void TintProviderArtwork()
    {
        TintImage(_difficultyIcon, ScoreSaberAccent);
        TintImage(_durationIcon, ScoreSaberAccent);
        TintImage(_playedIcon, ScoreSaberAccent);
        TintImage(_twoSaberModifierIcon, ScoreSaberAccent);
        TintImage(_secretModifierIcon, ScoreSaberAccent);
        TintImage(_scoreSaberProviderLogo, Color.white);
        TintImage(_beatLocatorLogo, Color.white);
    }

    private void ApplyReferenceTypography()
    {
        var referenceFont = GetReferenceFont();
        if (referenceFont == null)
        {
            return;
        }

        foreach (var label in new[]
                 {
                     _difficultyLabel,
                     _durationLabel,
                     _playedLabel,
                     _twoSaberModifierTitle,
                     _secretModifierTitle,
                     _twoSaberModifierDescription,
                     _secretModifierDescription,
                     _botSpeechText,
                     _findLabel
                 })
        {
            label.font = referenceFont;
        }

        _twoSaberModifierTitle.fontStyle = FontStyles.Bold;
        _secretModifierTitle.fontStyle = FontStyles.Bold;
        _twoSaberModifierDescription.fontStyle = FontStyles.Normal;
        _secretModifierDescription.fontStyle = FontStyles.Normal;
        _botSpeechText.fontStyle = FontStyles.Normal;
    }

    private static TMP_FontAsset? GetReferenceFont()
    {
        if (_referenceFontAttempted)
        {
            return _referenceFont;
        }

        _referenceFontAttempted = true;
        try
        {
            var systemFont = Font.CreateDynamicFontFromOSFont("Arial", 48);
            if (!systemFont)
            {
                return null;
            }

            systemFont.hideFlags = HideFlags.DontUnloadUnusedAsset;
            _referenceFont = TMP_FontAsset.CreateFontAsset(systemFont);
            _referenceFont.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            _referenceFont.hideFlags = HideFlags.DontUnloadUnusedAsset;
            Plugin.Log.Info("[ScoreSaber UI] Using Arial for reference typography.");
            return _referenceFont;
        }
        catch (Exception exception)
        {
            Plugin.Log.Warn($"[ScoreSaber UI] Sans font unavailable: {exception.Message}");
            return null;
        }
    }

    private static void TintImage(Image image, Color color)
    {
        image.color = Color.white;
        image.canvasRenderer.SetColor(color);
    }

    private static void InitializeRowBackground(
        Image backgroundImage,
        Sprite backgroundSprite)
    {
        backgroundImage.sprite = backgroundSprite;
        backgroundImage.raycastTarget = false;
        var backgroundRect = backgroundImage.rectTransform;
        backgroundRect.SetAsFirstSibling();
        backgroundRect.anchorMin = Vector2.zero;
        backgroundRect.anchorMax = Vector2.one;
        backgroundRect.pivot = new Vector2(0.5f, 0.5f);
        backgroundRect.anchoredPosition = Vector2.zero;
        backgroundRect.offsetMin = Vector2.zero;
        backgroundRect.offsetMax = Vector2.zero;
        backgroundRect.localScale = Vector3.one;

        backgroundImage.type = Image.Type.Simple;
        backgroundImage.preserveAspect = false;
        backgroundImage.color = Color.white;
        backgroundImage.enabled = true;
    }

    private static BeatLeaderButtonVisual[] InitializeOptionGroup(
        RectTransform group,
        int selectedIndex,
        Action<int> selectionChanged,
        Sprite[] sprites,
        ButtonHoverFadeGroup hoverGroup)
    {
        var buttons = group.GetComponentsInChildren<Button>(true)
            .OrderBy(button => button.transform.GetSiblingIndex())
            .ToArray();
        var visuals = new BeatLeaderButtonVisual[buttons.Length];

        for (var index = 0; index < buttons.Length; index++)
        {
            var button = buttons[index];
            var label = button.GetComponentsInChildren<TMP_Text>(true)
                .First(text => !string.IsNullOrWhiteSpace(text.text));
            // Native button captions may live inside a separate Content rect.
            // Attach to the same rect as the artwork before stretching them.
            label.rectTransform.SetParent(button.transform, false);
            DisableLayoutComponents(label.rectTransform);
            IgnoreLayout(label.rectTransform);
            var referenceFont = GetReferenceFont();
            if (referenceFont != null) label.font = referenceFont;
            label.fontStyle = FontStyles.Italic;
            label.fontWeight = FontWeight.Medium;
            label.fontSize = label.text.Length >= 9 ? 2.6f : 2.8f;
            label.color = Color.white;
            label.enableAutoSizing = false;
            label.enableWordWrapping = false;
            label.alignment = TextAlignmentOptions.Center;
            label.margin = Vector4.zero;
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            label.rectTransform.offsetMin = Vector2.zero;
            label.rectTransform.offsetMax = Vector2.zero;
            label.rectTransform.localScale = Vector3.one;
            var visual = button.gameObject.AddComponent<BeatLeaderButtonVisual>();
            visual.Initialize(button, sprites, hoverGroup, index == selectedIndex,
                selectionLabel: label);

            var buttonIndex = index;
            button.onClick.AddListener(
                () => selectionChanged(buttonIndex));
            visuals[index] = visual;
        }

        return visuals;
    }

    private static BeatLeaderButtonVisual InitializeModifier(
        Button button,
        TMP_Text title,
        TMP_Text description,
        Sprite[] sprites,
        ButtonHoverFadeGroup hoverGroup,
        bool selected)
    {
        var visual = button.gameObject.AddComponent<BeatLeaderButtonVisual>();
        visual.Initialize(button, sprites, hoverGroup, selected,
            captions: new[] { title, description });
        return visual;
    }

    private static Sprite[] LoadButtonStates(string folder, bool toggle = false, string? prefix = null)
    {
        var states = new[] { "default", "hover", "pressed" };
        var sprites = new Sprite[6];
        for (var index = 0; index < sprites.Length; index++)
        {
            var selection = toggle ? (index < 3 ? "off_" : "on_") : string.Empty;
            var name = (prefix == null ? string.Empty : prefix + "_") +
                       selection + states[index % 3];
            sprites[index] = RankingSelectViewSupport.LoadSprite(
                $"BeatLocator.Assets.ScoreSaber.{folder}.{name}.png");
        }
        return sprites;
    }

    private static void ApplySelection(
        BeatLeaderButtonVisual[] visuals,
        int selectedIndex)
    {
        for (var index = 0; index < visuals.Length; index++)
        {
            visuals[index].SetSelected(index == selectedIndex);
        }
    }

    private IEnumerator RebuildMenuLayoutNextFrame()
    {
        yield return null;
        LayoutMenu();
        ForceMenuLayoutRebuild();
        LogLayoutGeometry();
    }

    private void LayoutMenu()
    {
        DisableLayoutComponents(_menuRoot);
        DisableLayoutComponents(_headerRow);
        ConfigureFixedRect(_menuRoot, new Vector2(112f, 136f),
            new Vector2(0f, 25.8f));
        ConfigureFixedRect(_headerRow, new Vector2(112f, 10f),
            new Vector2(0f, 23.2f));
        ConfigureFixedRect(_scoreSaberProviderLogo.rectTransform,
            new Vector2(6.2f, 6.2f), new Vector2(-38.5f, 0f));
        ConfigureFixedRect(_beatLocatorLogo.rectTransform,
            new Vector2(60f, 7.3f), Vector2.zero);
        ConfigureFixedRect(_difficultyRow, new Vector2(112f, 12.5f),
            new Vector2(0f, 7.4f));
        ConfigureFixedRect(_durationRow, new Vector2(112f, 12.5f),
            new Vector2(0f, -6f));
        ConfigureFixedRect(_playedRow, new Vector2(112f, 12.5f),
            new Vector2(0f, -19.4f));
        ConfigureFixedRect(_modifierOptions, new Vector2(112f, 12.5f),
            new Vector2(0f, -32.8f));
        ConfigureFixedRect(_botSpeechRow, new Vector2(112f, 12f),
            new Vector2(0f, -45.55f));
        ConfigureFixedRect((RectTransform)_findButton.transform,
            new Vector2(112f, 11.15f), new Vector2(0f, -57.4f));
        ConfigureFixedRect((RectTransform)_gameplaySettingsButton.transform,
            new Vector2(6.2f, 6.2f), new Vector2(-64.2f, 7.4f));
        ConfigureFixedRect((RectTransform)_exitButton.transform,
            new Vector2(6.2f, 6.2f), new Vector2(64.2f, -15.8f));
        ConfigureFixedRect(_exitArtwork.rectTransform,
            new Vector2(5.1f, 5.1f), Vector2.zero);

        ConfigureRowContent(
            _difficultyRow,
            _difficultyIcon,
            _difficultyLabel,
            _difficultyOptions);
        ConfigureRowContent(
            _durationRow,
            _durationIcon,
            _durationLabel,
            _durationOptions);
        ConfigureRowContent(
            _playedRow,
            _playedIcon,
            _playedLabel,
            _playedOptions);
        ConfigureModifierContent(
            _twoSaberModifierButton,
            _twoSaberModifierIcon,
            _twoSaberModifierTitle,
            _twoSaberModifierDescription);
        ConfigureModifierContent(
            _secretModifierButton,
            _secretModifierIcon,
            _secretModifierTitle,
            _secretModifierDescription);
        _findLabel.rectTransform.SetParent(_findButton.transform, false);
        ConfigureFixedRect(_findLabel.rectTransform,
            new Vector2(96f, 10f), new Vector2(-1.5f, 0f));
        _findLabel.fontStyle = FontStyles.Bold | FontStyles.Italic;
        _findLabel.fontSize = 8f;
        _findLabel.enableAutoSizing = true;
        _findLabel.fontSizeMin = 6f;
        _findLabel.fontSizeMax = 8f;
        _findLabel.enableWordWrapping = false;
        _findLabel.alignment = TextAlignmentOptions.Center;
        ConfigureBotContent();
        _modifierLayout?.Refresh();
        ApplyBotLayout(_botCollapseAmount);
    }

    private void ConfigureBotContent()
    {
        DisableLayoutComponents(_botSpeechRow);
        ConfigureFixedRect((RectTransform)_botButton.transform,
            new Vector2(9.4f, 9.86f), new Vector2(-47.3f, 0.4f));
        ConfigureFixedRect(_botArtwork.rectTransform,
            new Vector2(10.7f, 10f), Vector2.zero);
        ConfigureFixedRect(_botSpeechBackground.rectTransform,
            new Vector2(95.4f, 11f), new Vector2(8.3f, 0f));
        ConfigureFixedRect(_botSpeechText.rectTransform,
            new Vector2(89.5f, 8.4f), new Vector2(9.1f, 0.1f));
        _botSpeechText.enableAutoSizing = false;
        _botSpeechText.fontSize = BotSpeechLargeFontSize;
        _botSpeechText.enableWordWrapping = false;
        _botSpeechText.overflowMode = TextOverflowModes.Overflow;
        _botSpeechText.alignment = TextAlignmentOptions.MidlineLeft;
        _botSpeechText.margin = Vector4.zero;
        ConfigureFixedRect(_findArtwork.rectTransform,
            new Vector2(112f, 11.15f), Vector2.zero);
    }

    private static void ConfigureRowContent(
        RectTransform row,
        Image icon,
        TMP_Text label,
        RectTransform options)
    {
        DisableLayoutComponents(row);
        DisableLayoutComponents(options);
        ConfigureFixedRect(icon.rectTransform,
            new Vector2(6f, 6f), new Vector2(-50.2f, 0f));
        ConfigureFixedRect(label.rectTransform,
            new Vector2(23f, 8f), new Vector2(-33.6f, -0.65f));
        label.fontWeight = FontWeight.SemiBold;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.lineSpacing = -8f;
        ConfigureFixedRect(options,
            new Vector2(73.4f, 6.9f), new Vector2(15.7f, 0f));

        var buttons = options.GetComponentsInChildren<Button>(true)
            .OrderBy(button => button.transform.GetSiblingIndex())
            .ToArray();
        const float spacing = 0.6f;
        var buttonWidth =
            (73.4f - spacing * (buttons.Length - 1)) / buttons.Length;
        var firstCenter = -73.4f * 0.5f + buttonWidth * 0.5f;
        for (var index = 0; index < buttons.Length; index++)
        {
            ConfigureFixedRect(
                (RectTransform)buttons[index].transform,
                new Vector2(buttonWidth, 6.9f),
                new Vector2(
                    firstCenter + index * (buttonWidth + spacing),
                    0f));
        }
    }

    private static void ConfigureModifierContent(
        Button button,
        Image icon,
        TMP_Text title,
        TMP_Text description)
    {
        var buttonRect = (RectTransform)button.transform;
        DisableLayoutComponents(buttonRect);
        icon.enabled = false;
        icon.raycastTarget = false;
        title.rectTransform.SetParent(buttonRect, false);
        description.rectTransform.SetParent(buttonRect, false);
        ConfigureStretchedTextRect(
            title.rectTransform,
            18.6f,
            0.75f,
            2.1f,
            3.5f);
        ConfigureStretchedTextRect(
            description.rectTransform,
            18.6f,
            0.55f,
            -2f,
            4.5f);
        title.fontStyle = FontStyles.Bold;
        title.fontWeight = FontWeight.Bold;
        title.fontSize = 3.1f;
        title.enableAutoSizing = true;
        title.fontSizeMin = 2.7f;
        title.fontSizeMax = 3.1f;
        title.enableWordWrapping = false;
        description.fontStyle = FontStyles.Normal;
        description.fontWeight = FontWeight.Regular;
        description.fontSize = 2.45f;
        description.enableAutoSizing = true;
        description.fontSizeMin = 2.15f;
        description.fontSizeMax = 2.45f;
        description.enableWordWrapping = true;
        description.lineSpacing = 0f;
        description.margin = Vector4.zero;
    }

    private static void ConfigureStretchedTextRect(
        RectTransform rectTransform,
        float left,
        float right,
        float centerY,
        float height)
    {
        IgnoreLayout(rectTransform);
        rectTransform.anchorMin = new Vector2(0f, 0.5f);
        rectTransform.anchorMax = new Vector2(1f, 0.5f);
        rectTransform.pivot = new Vector2(0f, 0.5f);
        rectTransform.offsetMin = new Vector2(left, centerY - height * 0.5f);
        rectTransform.offsetMax = new Vector2(-right, centerY + height * 0.5f);
        rectTransform.localScale = Vector3.one;
    }

    private static void DisableLayoutComponents(RectTransform root)
    {
        foreach (var layoutGroup in root.GetComponents<LayoutGroup>())
        {
            layoutGroup.enabled = false;
        }

        foreach (var sizeFitter in root.GetComponents<ContentSizeFitter>())
        {
            sizeFitter.enabled = false;
        }
    }

    private static void ConfigureFixedRect(
        RectTransform rectTransform,
        Vector2 size,
        Vector2 position)
    {
        IgnoreLayout(rectTransform);
        rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        rectTransform.pivot = new Vector2(0.5f, 0.5f);
        rectTransform.sizeDelta = size;
        rectTransform.anchoredPosition = position;
        rectTransform.localScale = Vector3.one;
    }

    private static void IgnoreLayout(RectTransform rectTransform)
    {
        var layoutElement = rectTransform.GetComponent<LayoutElement>() ??
                            rectTransform.gameObject
                                .AddComponent<LayoutElement>();
        layoutElement.ignoreLayout = true;
    }

    private void ForceMenuLayoutRebuild()
    {
        RankingSelectViewSupport.ForceLayout(_menuRoot);
        _modifierLayout?.Refresh();
    }

    private void LogLayoutGeometry()
    {
        Plugin.Log.Info(
            "[ScoreSaber UI] " +
            DescribeRect("root", _menuRoot) + "; " +
            DescribeRect("difficulty", _difficultyRow) + "; " +
            DescribeRect("duration", _durationRow) + "; " +
            DescribeRect("played", _playedRow) + "; " +
            DescribeRect("modifiers", _modifierOptions) + "; " +
            DescribeRect("botSpeech", _botSpeechRow) + "; " +
            DescribeRect("find", (RectTransform)_findButton.transform) + "; " +
            DescribeRect("exit", (RectTransform)_exitButton.transform));
    }

    private static string DescribeRect(string name, RectTransform rectTransform)
    {
        return $"{name}[anchor={rectTransform.anchoredPosition}, " +
               $"size={rectTransform.rect.size}, " +
               $"world={rectTransform.position}]";
    }
}
