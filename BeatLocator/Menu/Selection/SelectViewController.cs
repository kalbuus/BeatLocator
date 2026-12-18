using System.Collections;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.ViewControllers;
using IPA.Loader;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace BeatLocator.Menu;

public class SelectViewController : BSMLAutomaticViewController
{
    private const string FeedbackUrl =
        "https://docs.google.com/forms/d/e/1FAIpQLScuMAm1XBrDSmW3VGs5oYQw_WkMC3xXz_o9N_OV9fYRN0LJzQ/viewform?usp=sharing&ouid=110581073513055024563";
    [UIComponent("bs")] private Button _bs = null!;
    [UIComponent("bl")] private Button _bl = null!;
    [UIComponent("ss")] private Button _ss = null!;
    [UIComponent("feedback")] private Button _feedback = null!;
    [UIComponent("credits")] private Button _credits = null!;
    [UIComponent("cross")] private Button _cross = null!;
    [UIComponent("debug")] private Button _debug = null!;
    [UIComponent("menu-root")] private RectTransform _menuRoot = null!;

    private bool IsBeatLeaderInstalled => PluginManager.GetPluginFromId("BeatLeader") != null;
    private bool IsScoreSaberInstalled => PluginManager.GetPluginFromId("ScoreSaber") != null;
    [UIValue("beatLeaderButtonHover")]
    public string BeatLeaderButtonHover => IsBeatLeaderInstalled ? "Play BL's Rating Maps Based On Your Skills" : "BeatLeader Mod Is Not Installed";
    [UIValue("scoreSaberButtonHover")]
    public string ScoreSaberButtonHover => IsScoreSaberInstalled ? "Play ScoreSaber Ranked Maps Based On Your Skills" : "ScoreSaber Mod Is Not Installed";

    private BeatLocatorFlowCoordinator _flowCoordinator = null!;
    [Inject]
    private void Construct(BeatLocatorFlowCoordinator flowCoordinator)
    {
        _flowCoordinator = flowCoordinator;
    }

    [UIAction("#post-parse")]
    private void PostParse()
    {
        MenuArtwork.Root(_menuRoot);
        var group = _menuRoot.gameObject.AddComponent<ButtonHoverFadeGroup>();
        void Card(Button button, string name, float x, bool available)
        {
            button.interactable = available;
            MenuArtwork.Button(button, group, "Main", name, x, -14f, 36.1f, 58.4f);
            MenuArtwork.Caption(button, 0f, -12f, 35f, 8f, 5.3f);
            if (!available) button.gameObject.AddComponent<CanvasGroup>().alpha = 0.45f;
        }
        Card(_bs, "bs", -37.95f, true);
        Card(_bl, "bl", 0f, IsBeatLeaderInstalled);
        Card(_ss, "ss", 37.95f, IsScoreSaberInstalled);
        MenuArtwork.Button(_feedback, group, "Main", "feedback", -24f, -57.4f, 45.3f, 11.5f);
        MenuArtwork.Button(_credits, group, "Main", "credits", 24f, -57.4f, 45.3f, 11.5f);
        MenuArtwork.Caption(_feedback, 6f, 0f, 27f, 9f, 4.5f);
        MenuArtwork.Caption(_credits, 6f, 0f, 27f, 9f, 4.5f);
        MenuArtwork.Button(_cross, group, "Main", "cross", 64.2f, 23.2f, 6.2f, 6.2f);
        if (_debug) MenuArtwork.Place(_debug.transform, -64f, 23.2f, 15f, 7f);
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

    [UIAction("creditsPressed")]
    private void OnCreditsPressed() =>
        _flowCoordinator.ShowPopup("CREDITS", "BeatLocator by kalbuus\n\nMap services\nBeatSaver  •  BeatLeader  •  ScoreSaber");

    [UIAction("bsPressed")]
    private void OnBeatSaverPressed()
    {
        _flowCoordinator.ShowBeatSaverSelect();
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
