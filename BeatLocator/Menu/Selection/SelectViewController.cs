using System;
using System.Collections;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using System.Threading;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using BeatSaberMarkupLanguage.Parser;
using BeatSaberMarkupLanguage.ViewControllers;
using HMUI;
using IPA.Loader;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace BeatLocator.Menu;

public class SelectViewController : BSMLAutomaticViewController
{
    private const string FeedbackUrl =
        "https://docs.google.com/forms/d/e/1FAIpQLScuMAm1XBrDSmW3VGs5oYQw_WkMC3xXz_o9N_OV9fYRN0LJzQ/viewform?usp=sharing&ouid=110581073513055024563";
    private const string CreditsUrl =
        "https://raw.githubusercontent.com/kalbuus/BeatLocator/main/CREDITS.md";
    private static readonly HttpClient CreditsClient = new HttpClient(
        new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(8),
        MaxResponseContentBufferSize = 16 * 1024
    };
    private const string NineSliceResource =
        "BeatLocator.Assets.9slice_bg.png";
    private const string ExitIconResource =
        "BeatLocator.Assets.x_mark.png";

    [UIComponent("exit-button")]
    private Button _exitButton = null!;
    [UIComponent("exit-icon")]
    private Image _exitIcon = null!;
    [UIComponent("menu-root")]
    private RectTransform _menuRoot = null!;
    [UIComponent("credits-text")]
    private TMP_Text _creditsText = null!;
    [UIParams]
    private BSMLParserParams _parserParams = null!;
    private CancellationTokenSource? _creditsRequest;

    [UIComponent("beatsaver-button")]
    private Button _beatSaverButton = null!;
    [UIComponent("beatsaver-background")]
    private Image _beatSaverBackground = null!;
    [UIComponent("beatsaver-logo")]
    private Image _beatSaverLogo = null!;
    [UIComponent("beatsaver-label")]
    private TMP_Text _beatSaverLabel = null!;
    [UIComponent("beatleader-button")]
    private Button _beatLeaderButton = null!;
    [UIComponent("beatleader-background")]
    private Image _beatLeaderBackground = null!;
    [UIComponent("beatleader-logo")]
    private Image _beatLeaderLogo = null!;
    [UIComponent("beatleader-label")]
    private TMP_Text _beatLeaderLabel = null!;
    [UIComponent("scoresaber-button")]
    private Button _scoreSaberButton = null!;
    [UIComponent("scoresaber-background")]
    private Image _scoreSaberBackground = null!;
    [UIComponent("scoresaber-logo")]
    private Image _scoreSaberLogo = null!;
    [UIComponent("scoresaber-label")]
    private TMP_Text _scoreSaberLabel = null!;

    private bool IsBeatLeaderInstalled => PluginManager.GetPluginFromId("BeatLeader") != null;
    private bool IsScoreSaberInstalled => PluginManager.GetPluginFromId("ScoreSaber") != null;
    [UIValue("beatLeaderButtonHover")]
    public string BeatLeaderButtonHover => IsBeatLeaderInstalled ? "Play BL's Rating Maps Based On Your Skills" : "BeatLeader Mod Is Not Installed";
    [UIValue("scoreSaberButtonHover")]
    public string ScoreSaberButtonHover => IsScoreSaberInstalled ? "Play ScoreSaber Ranked Maps Based On Your Skills" : "ScoreSaber Mod Is Not Installed";

    private BeatLocatorFlowCoordinator _flowCoordinator = null!;
    private Sprite? _nineSliceSprite;
    private Sprite? _exitIconSprite;

    [Inject]
    private void Construct(BeatLocatorFlowCoordinator flowCoordinator)
    {
        _flowCoordinator = flowCoordinator;
    }

    [UIAction("#post-parse")]
    private void PostParse()
    {
        _creditsText.alignment = TextAlignmentOptions.Center;
        _creditsText.enableAutoSizing = true;
        _creditsText.fontSizeMin = 2.5f;
        _creditsText.fontSizeMax = 4f;
        _creditsText.overflowMode = TextOverflowModes.Ellipsis;
        _nineSliceSprite ??= RankingSelectViewSupport.LoadSprite(NineSliceResource);
        _exitIconSprite ??= RankingSelectViewSupport.LoadSprite(ExitIconResource);
        var exitVisual = _exitButton.gameObject
            .AddComponent<ExitButtonVisual>();
        exitVisual.Initialize(
            _exitButton,
            _exitIcon,
            _nineSliceSprite,
            _exitIconSprite);

        _beatLeaderButton.interactable = IsBeatLeaderInstalled;
        _scoreSaberButton.interactable = IsScoreSaberInstalled;

        RemoveNativeButtonBackground(
            _beatSaverButton,
            _beatSaverBackground,
            _beatSaverLogo,
            _beatSaverLabel);
        RemoveNativeButtonBackground(
            _beatLeaderButton,
            _beatLeaderBackground,
            _beatLeaderLogo,
            _beatLeaderLabel);
        RemoveNativeButtonBackground(
            _scoreSaberButton,
            _scoreSaberBackground,
            _scoreSaberLogo,
            _scoreSaberLabel);
    }

    protected override void DidActivate(
        bool firstActivation,
        bool addedToHierarchy,
        bool screenSystemEnabling)
    {
        base.DidActivate(
            firstActivation,
            addedToHierarchy,
            screenSystemEnabling);
        ForceMenuLayoutRebuild();
        StartCoroutine(RebuildMenuLayoutNextFrame());
    }

    protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling)
    {
        CancelCreditsRequest();
        base.DidDeactivate(removedFromHierarchy, screenSystemDisabling);
    }

    private IEnumerator RebuildMenuLayoutNextFrame()
    {
        yield return null;
        ForceMenuLayoutRebuild();
    }

    private void ForceMenuLayoutRebuild()
    {
        if (!_menuRoot)
        {
            return;
        }

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(_menuRoot);
        Canvas.ForceUpdateCanvases();
    }

    private static void RemoveNativeButtonBackground(
        Button button,
        Image customBackground,
        Image customLogo,
        TMP_Text customLabel)
    {
        button.transition = Selectable.Transition.None;

        foreach (var staticAnimations in
                 button.GetComponentsInChildren<ButtonStaticAnimations>(true))
        {
            staticAnimations.enabled = false;
        }

        foreach (var spriteSwap in
                 button.GetComponentsInChildren<ButtonSpriteSwap>(true))
        {
            spriteSwap.enabled = false;
        }

        foreach (var animation in
                 button.GetComponentsInChildren<Animation>(true))
        {
            animation.Stop();
            animation.enabled = false;
        }

        foreach (var strokable in
                 button.GetComponentsInChildren<Strokable>(true))
        {
            strokable.SetType(Strokable.StrokeType.None);
            strokable.enabled = false;
        }

        foreach (var graphic in button.GetComponentsInChildren<Graphic>(true))
        {
            if (graphic == customBackground ||
                graphic == customLogo ||
                graphic == customLabel)
            {
                continue;
            }

            graphic.raycastTarget = false;
            graphic.enabled = false;
        }

        customBackground.enabled = true;
        customBackground.color = Color.white;
        customBackground.raycastTarget = true;
        button.targetGraphic = customBackground;

        var backgroundTransition =
            button.gameObject.GetComponent<PlatformButtonBackgroundTransition>() ??
            button.gameObject.AddComponent<PlatformButtonBackgroundTransition>();
        backgroundTransition.Initialize(button, customBackground);
    }

    [UIAction("blPressed")]
    private void OnBeatLeaderPressed()
    {
        if (!IsBeatLeaderInstalled)
        {
            Plugin.Log.Warn("BeatLeader was selected, but the BeatLeader plugin is not installed.");
            return;
        }

        _flowCoordinator.ShowBeatLeaderSelect();
    }

    [UIAction("scPressed")]
    private void OnScoreSaberPressed()
    {
        if (!IsScoreSaberInstalled)
        {
            Plugin.Log.Warn("ScoreSaber was selected, but the ScoreSaber plugin is not installed.");
            return;
        }

        _flowCoordinator.ShowScoreSaberSelect();
    }

    [UIAction("feedbackPressed")]
    private void OnFeedbackPressed()
    {
        UnityEngine.Application.OpenURL(FeedbackUrl);
    }

    [UIAction("creditsPressed")]
    private async void OnCreditsPressed()
    {
        CancelCreditsRequest();
        using var source = new CancellationTokenSource();
        _creditsRequest = source;

        ShowBundledCredits();
        _parserParams.EmitEvent("show-credits");
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, CreditsUrl);
            request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
            request.Headers.UserAgent.ParseAdd(Plugin.UserAgent);
            using var response = await CreditsClient.SendAsync(request, source.Token);
            response.EnsureSuccessStatusCode();
            var markdown = await response.Content.ReadAsStringAsync();
            if (string.IsNullOrWhiteSpace(markdown))
                throw new InvalidDataException("GitHub returned an empty credits file.");

            if (ReferenceEquals(_creditsRequest, source))
                SetCreditsText(FormatCredits(markdown), richText: false);
        }
        catch (Exception exception)
        {
            if (!ReferenceEquals(_creditsRequest, source)) return;

            Plugin.Log.Warn($"Could not load credits from GitHub: {exception.Message}");
        }
        finally
        {
            if (ReferenceEquals(_creditsRequest, source))
                _creditsRequest = null;
        }
    }

    [UIAction("closeCredits")]
    private void OnCloseCredits()
    {
        CancelCreditsRequest();
        _parserParams.EmitEvent("hide-credits");
    }

    private void CancelCreditsRequest()
    {
        var request = _creditsRequest;
        _creditsRequest = null;
        request?.Cancel();
    }

    private static string FormatCredits(string markdown)
    {
        var text = Regex.Replace(markdown, @"(?m)^#{1,6}[ \t]+", "");
        return Regex.Replace(text, @"(?m)^([ \t]*)[-*+][ \t]+", "$1• ").Trim();
    }

    private void ShowBundledCredits()
    {
        using var stream = typeof(SelectViewController).Assembly.GetManifestResourceStream("BeatLocator.Credits.md");
        if (stream == null)
        {
            SetCreditsText("Credits are unavailable.", richText: false);
            return;
        }

        // Only the bundled resource is rendered with TextMesh Pro markup.
        using var reader = new StreamReader(stream);
        var text = reader.ReadToEnd().Replace("\r\n", "\n").Trim();
        text = Regex.Replace(text, @"(?m)^([^#\n][^\n]*)$", "<b>$1</b>");
        text = Regex.Replace(text, @"(?m)^## (.+)$", "<color=#CFB5FF><size=85%>$1</size></color>");
        SetCreditsText(text, richText: true);
    }

    private void SetCreditsText(string text, bool richText)
    {
        _creditsText.richText = richText;
        _creditsText.text = text;
    }

    [UIValue("debugUiEnabled")]
    public bool DebugUiEnabled
    {
        get
        {
#if BEATLOCATOR_DEBUG_UI
            return true;
#else
            return false;
#endif
        }
    }

    [UIAction("debugUiPressed")]
    private void OnDebugUiPressed()
    {
#if BEATLOCATOR_DEBUG_UI
        _flowCoordinator.ShowDebugMenu();
#endif
    }

    [UIAction("exitPressed")]
    private void OnExitPressed()
    {
        _flowCoordinator.Exit();
    }

}
