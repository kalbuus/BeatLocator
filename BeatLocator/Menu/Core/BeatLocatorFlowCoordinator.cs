using BeatLocator.EvaluationManagers;
using BeatLocator.Dialogue;
using BeatLocator.Integrations;
using BeatLocator.PostLevel;
using BeatLocator.Settings;
using BeatLocator.WebUtils;
using HMUI;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Zenject;

namespace BeatLocator.Menu;

internal enum MapDownloadOutcome
{
    Installed,
    AlreadyInstalled,
    Canceled,
    TimedOut,
    Failed
}

/// <summary>
/// Owns BeatLocator's menu view and returns to the game's main menu on Back.
/// </summary>
internal sealed partial class BeatLocatorFlowCoordinator : FlowCoordinator
{
    private const int MapSearchTimeoutMilliseconds = 45000;
    private const int MapDownloadTimeoutMilliseconds = 120000;
    private const float LaunchFadeDurationSeconds = 0.15f;
    // Beat Saber's FadeIn reveals the final BeatLocator screen.
    private const float PostLevelRevealDurationSeconds = 0.15f;
    private const int FailedSoloSettleDelayMilliseconds = 450;
    private const int FailedTerminalWatchdogMilliseconds = 3000;
    private const int MainFlowStabilityTimeoutMilliseconds = 5000;
    private const int MainFlowSwitchTimeoutMilliseconds = 10000;
    private const float MenuLightsDimAlphaMultiplier = 0.45f;
    private const float MenuLightsTransitionDurationSeconds = 0.35f;

    private static readonly MethodInfo? ReplaceChildFlowCoordinatorMethod =
        typeof(FlowCoordinator).GetMethod(
            "ReplaceChildFlowCoordinator",
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            new[]
            {
                typeof(FlowCoordinator),
                typeof(Action),
                typeof(ViewController.AnimationDirection),
                typeof(bool)
            },
            null);

    private MainFlowCoordinator _mainFlowCoordinator = null!;
    private SoloFreePlayFlowCoordinator _soloFreePlayFlowCoordinator = null!;
    private MenuLightsManager _menuLightsManager = null!;
    private GameplaySetupViewController _gameplaySetupViewController = null!;
    private PlayerDataModel _playerDataModel = null!;
    private bool _gameplaySettingsVisible;
    private bool _postLevelCanceled;
    private int _operationGeneration;
    private EvaluatedDifficulty? _selectedMap;
    private CancellationTokenSource? _mapDownloadCancellationSource;
    private CancellationTokenSource? _levelOpenCancellationSource;
    private IPlatformUserModel _platformUserModel = null!;
    private LazyInject<SelectViewController> _selectViewController = null!;
    private LazyInject<BeatLeaderSelect> _beatLeaderSelect = null!;
    private LazyInject<ScoreSaberSelect> _scoreSaberSelect = null!;
    private LazyInject<BeatSaverSelect> _beatSaverSelect = null!;
    private ViewController? _activeRankingSelect;
    private LazyInject<RouletteAnimationViewController> _rouletteAnimationViewController = null!;
    private LazyInject<PpResultViewController> _ppResultViewController = null!;
    private LazyInject<PostLevelLoadingViewController> _postLevelLoadingViewController = null!;
    private LazyInject<PostLevelTerminalViewController> _postLevelTerminalViewController = null!;
    private SimpleDialogPromptViewController _popupViewController = null!;
    private readonly Queue<PopupRequest> _popupQueue = new Queue<PopupRequest>();
    private bool _popupPresented;
    private bool _mapSearchInProgress;
    private CancellationTokenSource? _mapSearchCancellationSource;
    private bool _mapDownloadInProgress;
    private object? _fadeInOutController;
    private bool _launchFadeActive;
    private bool _launchPromptDetectionActive;
    private bool _postLevelFadeActive;
    private RankingProvider _rankingProvider = RankingProvider.BeatLeader;
    private PluginConfig _config = null!;
    private RoulettePlaySessionManager _playSessionManager = null!;
    private bool _postLevelPresentationInProgress;
    private bool _postLevelFlowReady;
    private bool _nextSearchFromPostLevel;
    private PostLevelDisplayResult? _pendingPostLevelResult;
    private EvaluatedDifficulty? _postLevelRetrySelection;
    private bool _mainFlowSwitchInProgress;
    private int _mainFlowSwitchGeneration;
    private bool _menuLightsDimmed;
    private Coroutine? _providerPrewarmCoroutine;
    private Coroutine? _providerOpenCoroutine;
    private Coroutine? _roulettePrewarmCoroutine;
    private bool _providerTransitionPending;
    private static BeatLocatorFlowCoordinator? _activeInstance;

    [Inject]
    private void Construct(
        MainFlowCoordinator mainFlowCoordinator,
        SoloFreePlayFlowCoordinator soloFreePlayFlowCoordinator,
        MenuLightsManager menuLightsManager,
        GameplaySetupViewController gameplaySetupViewController,
        PlayerDataModel playerDataModel,
        IPlatformUserModel platformUserModel,
        LazyInject<SelectViewController> selectViewController,
        LazyInject<BeatLeaderSelect> beatLeaderSelect,
        LazyInject<ScoreSaberSelect> scoreSaberSelect,
        LazyInject<BeatSaverSelect> beatSaverSelect,
        LazyInject<RouletteAnimationViewController> rouletteAnimationViewController,
        LazyInject<PpResultViewController> ppResultViewController,
        LazyInject<PostLevelLoadingViewController> postLevelLoadingViewController,
        LazyInject<PostLevelTerminalViewController> postLevelTerminalViewController,
        SimpleDialogPromptViewController popupViewController,
        PluginConfig config,
        RoulettePlaySessionManager playSessionManager)
    {
        _activeInstance = this;
        _mainFlowCoordinator = mainFlowCoordinator;
        _soloFreePlayFlowCoordinator = soloFreePlayFlowCoordinator;
        _menuLightsManager = menuLightsManager;
        _gameplaySetupViewController = gameplaySetupViewController;
        _playerDataModel = playerDataModel;
        _platformUserModel = platformUserModel;
        _selectViewController = selectViewController;
        _beatLeaderSelect = beatLeaderSelect;
        _scoreSaberSelect = scoreSaberSelect;
        _beatSaverSelect = beatSaverSelect;
        _rouletteAnimationViewController = rouletteAnimationViewController;
        _ppResultViewController = ppResultViewController;
        _postLevelLoadingViewController = postLevelLoadingViewController;
        _postLevelTerminalViewController = postLevelTerminalViewController;
        _popupViewController = popupViewController;
        _config = config;
        _playSessionManager = playSessionManager;

        RefreshFadeInOutController();
        if (_fadeInOutController == null)
        {
            Plugin.Log.Warn(
                "Could not find Beat Saber's menu fade controller; " +
                "the level launch transition will use the default timing.");
        }
    }

    internal void Present()
    {
        if (ReferenceEquals(_mainFlowCoordinator.childFlowCoordinator, this))
        {
            Plugin.Log.Warn("BeatLocator flow is already presented.");
            return;
        }

        if (_mainFlowCoordinator.childFlowCoordinator != null ||
            _mainFlowCoordinator.isInTransition ||
            _mainFlowSwitchInProgress)
        {
            Plugin.Log.Warn(
                "BeatLocator flow was not presented because another main-menu flow " +
                "or transition currently owns the ScreenSystem.");
            return;
        }

        _mainFlowCoordinator.PresentFlowCoordinator(
            this,
            null,
            ViewController.AnimationDirection.Horizontal,
            false);
    }

    internal void ShowBeatLeaderSelect()
    {
        if (_providerTransitionPending) return;
        StopProviderPrewarm();

        _rankingProvider = RankingProvider.BeatLeader;
        var viewController = _beatLeaderSelect.Value;
        var preparedNow = viewController.PrepareForFirstPresentation();
        _activeRankingSelect = viewController;
        OpenProviderSelect(viewController, preparedNow);
    }

    internal void ShowScoreSaberSelect()
    {
        if (_providerTransitionPending) return;
        StopProviderPrewarm();

        _rankingProvider = RankingProvider.ScoreSaber;
        var viewController = _scoreSaberSelect.Value;
        var preparedNow = viewController.PrepareForFirstPresentation();
        _activeRankingSelect = viewController;
        OpenProviderSelect(viewController, preparedNow);
    }

    internal void ShowBeatSaverSelect()
    {
        if (_providerTransitionPending) return;
        StopProviderPrewarm();
        _rankingProvider = RankingProvider.BeatSaver;
        var viewController = _beatSaverSelect.Value;
        var preparedNow = viewController.PrepareForFirstPresentation();
        _activeRankingSelect = viewController;
        OpenProviderSelect(viewController, preparedNow);
    }

    private void OpenProviderSelect(ViewController viewController, bool preparedNow)
    {
        if (preparedNow)
        {
            _providerTransitionPending = true;
            _providerOpenCoroutine = StartCoroutine(
                OpenProviderAfterPreparation(viewController));
            return;
        }

        ReplaceTopViewController(
            viewController,
            PrewarmRouletteAfterProviderTransition,
            ForwardProviderAnimationType,
            ProviderAnimationDirection);
    }

    private IEnumerator OpenProviderAfterPreparation(ViewController viewController)
    {
        yield return null;
        _providerOpenCoroutine = null;
        _providerTransitionPending = false;
        if (!isActiveAndEnabled || !_selectViewController.Value.isActivated)
        {
            _activeRankingSelect = null;
            yield break;
        }

        ReplaceTopViewController(
            viewController,
            PrewarmRouletteAfterProviderTransition,
            ForwardProviderAnimationType,
            ProviderAnimationDirection);
    }

    internal void ShowRankingSelect()
    {
        if (ReturnFromDebugPreview()) return;
        CancelPendingOperations();
        ShowRankingSelect(null);
    }

    private void ShowRankingSelect(Action? transitionFinished)
    {
        _postLevelFlowReady = false;
        _postLevelRetrySelection = null;
        var viewController = _rankingProvider switch
        {
            RankingProvider.BeatSaver => (ViewController)_beatSaverSelect.Value,
            RankingProvider.ScoreSaber => _scoreSaberSelect.Value,
            _ => _beatLeaderSelect.Value
        };
        _activeRankingSelect = viewController;
        ReplaceTopViewController(
            viewController,
            transitionFinished,
            ReverseProviderAnimationType,
            ProviderAnimationDirection);
    }

    internal void PresentPostLevelResult(PostLevelDisplayResult result)
    {
        if (_postLevelCanceled) return;
        _rankingProvider = result.Provider;
        _pendingPostLevelResult = result;
        Plugin.Log.Info(
            $"[PP UI] Post-level result is ready for run {result.RunId}: {result.Outcome}.");
        TryShowPendingPostLevelResult();
    }

    internal async Task<bool> PresentPostLevelLoadingAsync(
        long runId,
        RankingProvider provider)
    {
        if (_postLevelPresentationInProgress || _postLevelFlowReady)
        {
            Plugin.Log.Warn("A BeatLocator post-level screen transition is already in progress.");
            FadeInAfterPostLevelTransition();
            return false;
        }

        _rankingProvider = provider;
        _selectedMap = _playSessionManager.LastSelection;
        _postLevelCanceled = false;
        var loadingViewController = _postLevelLoadingViewController.Value;
        loadingViewController.SetMessage(provider == RankingProvider.BeatSaver
            ? "LEVEL COMPLETED" : "CALCULATING PP");
        _postLevelPresentationInProgress = true;
        Plugin.Log.Info($"[PP UI] Opening loading screen for run {runId}.");
        return await PresentPostLevelLoadingAfterVanillaContinueAsync();
    }

    private async Task<bool> PresentPostLevelLoadingAfterVanillaContinueAsync()
    {
        var loadingViewController = _postLevelLoadingViewController.Value;
        try
        {
            var switched = await SwitchMainChildFlowAsync(
                _soloFreePlayFlowCoordinator,
                this,
                () =>
                {
                    Plugin.Log.Info("[PP UI] BeatLocator flow presented; activating loading view.");
                    _activeRankingSelect = null;
                    ReplaceTopViewController(
                        loadingViewController,
                        () =>
                        {
                            Plugin.Log.Info("[PP UI] Loading view is active.");
                            _postLevelPresentationInProgress = false;
                            _postLevelFlowReady = true;
                            FadeInAfterPostLevelTransition();
                            TryShowPendingPostLevelResult();
                        },
                        ViewController.AnimationType.None,
                        ViewController.AnimationDirection.Horizontal);
                },
                "post-level loading");
            if (!switched)
            {
                _postLevelPresentationInProgress = false;
                _postLevelFlowReady = false;
                FadeInAfterPostLevelTransition();
                return false;
            }
            return true;
        }
        catch (Exception exception)
        {
            _postLevelPresentationInProgress = false;
            FadeInAfterPostLevelTransition();
            Plugin.Log.Error($"[PP UI] Could not open the loading screen: {exception}");
            return false;
        }
    }

    internal async Task<bool> PresentPostLevelTerminalAsync(PostLevelTerminalResult result)
    {
        if (_postLevelPresentationInProgress || _postLevelFlowReady)
        {
            Plugin.Log.Warn("A BeatLocator post-level screen transition is already in progress.");
            FadeInAfterPostLevelTransition();
            return false;
        }

        _rankingProvider = result.Provider;
        _selectedMap = result.Selection;
        _postLevelCanceled = false;
        _postLevelRetrySelection = result.Selection;
        var terminalViewController = _postLevelTerminalViewController.Value;
        terminalViewController.SetLevelFailed(result.LevelFailed);
        _postLevelPresentationInProgress = true;
        Plugin.Log.Info(
            $"[PP UI] Opening {(result.LevelFailed ? "failed" : "quit")} screen " +
            $"for run {result.RunId}.");

        try
        {
            var switched = await SwitchMainChildFlowAsync(
                _soloFreePlayFlowCoordinator,
                this,
                () =>
                {
                    Plugin.Log.Info(
                        "[PP UI] BeatLocator flow presented; activating terminal view.");
                    _activeRankingSelect = null;
                    ReplaceTopViewController(
                        terminalViewController,
                        () =>
                        {
                            Plugin.Log.Info("[PP UI] Terminal view is active; removing black.");
                            _postLevelPresentationInProgress = false;
                            _postLevelFlowReady = true;
                            FadeInAfterPostLevelTransition();
                        },
                        ViewController.AnimationType.None,
                        ViewController.AnimationDirection.Horizontal);
                },
                "post-level terminal");
            if (!switched)
            {
                _postLevelPresentationInProgress = false;
                _postLevelFlowReady = false;
                FadeInAfterPostLevelTransition();
                return false;
            }
            return true;
        }
        catch (Exception exception)
        {
            _postLevelPresentationInProgress = false;
            FadeInAfterPostLevelTransition();
            Plugin.Log.Error($"[PP UI] Could not open the failed/quit screen: {exception}");
            return false;
        }
    }

    internal Task FadeOutForPostLevelTransitionAsync()
    {
        RefreshFadeInOutController();
        if (_fadeInOutController == null) return Task.CompletedTask;

        try
        {
            ApplyPostLevelBlackInstantly();
            _postLevelFadeActive = true;
            Plugin.Log.Info(
                "[PP UI] Applied Beat Saber's instant full-screen fade to black.");
            return Task.CompletedTask;
        }
        catch (Exception exception)
        {
            _postLevelFadeActive = false;
            Plugin.Log.Error($"[PP UI] Could not fade out the menu: {exception}");
            return Task.CompletedTask;
        }
    }

    private void ApplyPostLevelBlackInstantly()
    {
        if (_fadeInOutController == null) return;

        var fadeOutInstantMethod = _fadeInOutController.GetType().GetMethod(
                "FadeOutInstant",
                BindingFlags.Public | BindingFlags.Instance,
                null,
                Type.EmptyTypes,
                null)
            ?? throw new MissingMethodException(
                _fadeInOutController.GetType().Name,
                "FadeOutInstant()");
        fadeOutInstantMethod.Invoke(_fadeInOutController, Array.Empty<object>());

        // FadeOutInstant stops any running fade coroutine. If that coroutine
        // had already marked the controller as transitioning, clear the stale
        // flag because the zero-duration method itself does not do it.
        var transitionSetter = _fadeInOutController.GetType().GetMethod(
            "set_inTransition",
            BindingFlags.NonPublic | BindingFlags.Instance);
        transitionSetter?.Invoke(_fadeInOutController, new object[] { false });
    }

    private void RefreshFadeInOutController()
    {
        if (_mainFlowCoordinator == null) return;

        var currentController = typeof(MainFlowCoordinator).GetField(
                "_fadeInOut",
                BindingFlags.NonPublic | BindingFlags.Instance)
            ?.GetValue(_mainFlowCoordinator);
        if (currentController == null ||
            ReferenceEquals(currentController, _fadeInOutController))
        {
            return;
        }

        if (_fadeInOutController != null)
        {
            Plugin.Log.Info(
                "[PP UI] Menu fade controller changed; applying black to the current scene.");
        }

        _fadeInOutController = currentController;
        if (_postLevelFadeActive)
        {
            ApplyPostLevelBlackInstantly();
        }
    }

    internal static Task FadeOutActiveForPostLevelTransitionAsync()
    {
        var instance = _activeInstance;
        if (instance != null)
        {
            return instance.FadeOutForPostLevelTransitionAsync();
        }

        Plugin.Log.Warn(
            "[PP UI] Active menu fade controller is unavailable for the post-level transition.");
        return Task.CompletedTask;
    }

    internal static void RecoverActivePostLevelTransition()
    {
        var instance = _activeInstance;
        if (instance != null)
        {
            instance.RecoverStalledPostLevelTransition();
        }
    }

    internal static void PresentPendingFailedTerminalWhenSoloReady()
    {
        var instance = _activeInstance;
        if (instance == null)
        {
            Plugin.Log.Error(
                "[PP UI] Cannot present the pending failed terminal: " +
                "the active BeatLocator flow is unavailable.");
            return;
        }

        instance.PresentPendingFailedTerminalWhenSoloReadyAsync();
    }

    private async void PresentPendingFailedTerminalWhenSoloReadyAsync()
    {
        var uiState = PostLevelUiState.Instance;
        if (uiState == null ||
            !uiState.TryTakeTerminal(out var terminal) ||
            terminal?.LevelFailed != true)
        {
            // A live PostLevelMenuPresenter may already own this terminal.
            return;
        }

        Plugin.Log.Info(
            $"[PP UI] Flow coordinator claimed pending failed terminal for run " +
            $"{terminal.RunId}.");

        // Use the same transition that already works for the completed-level
        // loading screen: keep the global layer fully black while vanilla
        // restores Solo, replace Solo with BeatLocator, then remove black only
        // from the terminal view's activation callback.
        await Task.Delay(FailedSoloSettleDelayMilliseconds);
        await FadeOutForPostLevelTransitionAsync();
        Plugin.Log.Info(
            $"[PP UI] Black screen is holding; presenting failed terminal for run " +
            $"{terminal.RunId} through the standard post-level flow.");
        await PresentPostLevelTerminalAsync(terminal);
        await Task.Delay(FailedTerminalWatchdogMilliseconds);
        if (IsPostLevelFadeActive)
        {
            Plugin.Log.Error(
                $"[PP UI] Failed terminal for run {terminal.RunId} did not finish opening.");
            RecoverStalledPostLevelTransition();
        }
    }

    internal bool IsPostLevelFadeActive => _postLevelFadeActive;
    internal static bool ShouldHoldPostLevelBlack =>
        _activeInstance?._postLevelFadeActive == true;

    internal void RecoverStalledPostLevelTransition()
    {
        _postLevelPresentationInProgress = false;
        _postLevelFlowReady = false;
        FadeInAfterPostLevelTransition();
    }

    internal void FadeInAfterPostLevelTransition()
    {
        RefreshFadeInOutController();
        if (!_postLevelFadeActive || _fadeInOutController == null) return;

        _postLevelFadeActive = false;
        try
        {
            var fadeInMethod = _fadeInOutController.GetType().GetMethod(
                "FadeIn",
                BindingFlags.Public | BindingFlags.Instance,
                null,
                new[] { typeof(float) },
                null)
                ?? throw new MissingMethodException(
                    _fadeInOutController.GetType().Name,
                    "FadeIn(float)");
            fadeInMethod.Invoke(
                _fadeInOutController,
                new object[] { PostLevelRevealDurationSeconds });
        }
        catch (Exception exception)
        {
            Plugin.Log.Error($"[PP UI] Could not fade the menu back in: {exception}");
        }
    }

    private void TryShowPendingPostLevelResult()
    {
        if (!_postLevelFlowReady ||
            _postLevelPresentationInProgress ||
            _pendingPostLevelResult == null)
        {
            return;
        }

        var result = _pendingPostLevelResult;
        _pendingPostLevelResult = null;
        var resultViewController = _ppResultViewController.Value;
        resultViewController.SetResult(result);
        _postLevelPresentationInProgress = true;
        ReplaceTopViewController(
            resultViewController,
            () => _postLevelPresentationInProgress = false,
            ViewController.AnimationType.In,
            ViewController.AnimationDirection.Horizontal);
    }

    internal void StartNextRoulette()
    {
        if (ReturnFromDebugPreview()) return;
        CancelPendingOperations();
        var generation = _operationGeneration;
        _postLevelFlowReady = false;
        _nextSearchFromPostLevel = true;
        var loadingViewController = _postLevelLoadingViewController.Value;
        loadingViewController.SetMessage("FINDING NEXT SONG");
        ReplaceTopViewController(
            loadingViewController,
            () =>
            {
                if (generation == _operationGeneration) RepeatLastSearch();
            },
            ViewController.AnimationType.In,
            ViewController.AnimationDirection.Horizontal);
    }

    internal void RetryPostLevelMap()
    {
        if (ReturnFromDebugPreview()) return;
        var selection = _postLevelRetrySelection;
        if (selection == null)
        {
            ShowPopup("RETRY UNAVAILABLE", "The previous roulette map is no longer available.");
            return;
        }

        _postLevelFlowReady = false;
        var generation = _operationGeneration;
        var loadingViewController = _postLevelLoadingViewController.Value;
        loadingViewController.SetMessage("LOADING LEVEL");
        ReplaceTopViewController(
            loadingViewController,
            () =>
            {
                if (generation == _operationGeneration)
                    RetryPostLevelMapAsync(selection, generation);
            },
            ViewController.AnimationType.In,
            ViewController.AnimationDirection.Horizontal);
    }

    private async void RetryPostLevelMapAsync(EvaluatedDifficulty selection, int generation)
    {
        if (await PlayMapAsync(selection)) return;
        if (generation != _operationGeneration) return;

        ShowRankingSelect();
        ShowPopup("RETRY FAILED", "Beat Saber could not reopen the previous roulette map.");
    }

    private void RepeatLastSearch()
    {
        if (_rankingProvider == RankingProvider.BeatSaver)
        {
            _beatSaverSelect.Value.RepeatLastSearch();
            return;
        }
        if (_rankingProvider == RankingProvider.ScoreSaber)
        {
            _scoreSaberSelect.Value.RepeatLastSearch();
            return;
        }

        _beatLeaderSelect.Value.RepeatLastSearch();
    }

    internal void ShowSelect()
    {
#if BEATLOCATOR_DEBUG_UI
        _debugPreviewActive = false;
#endif
        CancelPendingOperations();
        HideGameplaySettings();
        _activeRankingSelect = null;

        ReplaceTopViewController(
            _selectViewController.Value,
            null,
            ReverseProviderAnimationType,
            ProviderAnimationDirection);
    }

    private void ShowRoulette()
    {
        var roulette = _rouletteAnimationViewController.Value;
        var preparedNow = roulette.PrepareForFirstPresentation();
        if (preparedNow)
        {
            StartCoroutine(ShowRouletteAfterPreparation(roulette));
            return;
        }

        ReplaceTopViewController(
            roulette,
            null,
            ForwardProviderAnimationType,
            ProviderAnimationDirection);
    }

    private IEnumerator ShowRouletteAfterPreparation(ViewController roulette)
    {
        var generation = _operationGeneration;
        yield return null;
        if (!isActiveAndEnabled || generation != _operationGeneration) yield break;

        ReplaceTopViewController(
            roulette,
            null,
            ForwardProviderAnimationType,
            ProviderAnimationDirection);
    }

    private void PrewarmRouletteAfterProviderTransition()
    {
        _roulettePrewarmCoroutine ??= StartCoroutine(PrewarmRouletteView());
    }

    private IEnumerator PrewarmRouletteView()
    {
        yield return null;
        if (_activeRankingSelect != null &&
            _activeRankingSelect.isActivated &&
            !_mapSearchInProgress)
        {
            _rouletteAnimationViewController.Value.PrepareForFirstPresentation();
        }
        _roulettePrewarmCoroutine = null;
    }

    // Keep the provider's forward and return paths opposite on the same axis.
    // BeatSaver enters from the left and returns in the opposite direction.
    // ScoreSaber uses the opposite horizontal transition; BeatLeader is vertical.
    private ViewController.AnimationType ForwardProviderAnimationType =>
        _rankingProvider == RankingProvider.ScoreSaber
            ? ViewController.AnimationType.In
            : ViewController.AnimationType.Out;

    private ViewController.AnimationType ReverseProviderAnimationType =>
        _rankingProvider == RankingProvider.ScoreSaber
            ? ViewController.AnimationType.Out
            : ViewController.AnimationType.In;

    private ViewController.AnimationDirection ProviderAnimationDirection =>
        _rankingProvider == RankingProvider.BeatLeader
            ? ViewController.AnimationDirection.Vertical
            : ViewController.AnimationDirection.Horizontal;

    internal void FindBeatLeaderMapAsync(
        bool played,
        float starBuffer,
        bool onlyTwoSaber,
        bool secretDifficulty,
        int mapBalance,
        int mapDifficulty,
        SongDurationFilter durationFilter,
        int count)
    {
        var songSpeed = RecommendationGameplaySettings.GetSongSpeed(_playerDataModel);
        RunMapSearchAsync(
            RankingProvider.BeatLeader,
            secretDifficulty,
            cancellationToken => BLEvaluationManager.FindMapsAsync(
                played,
                starBuffer,
                onlyTwoSaber,
                mapBalance,
                mapDifficulty,
                durationFilter,
                count,
                _config,
                cancellationToken,
                songSpeed));
    }

    internal void FindScoreSaberMapAsync(
        ScoreSaberPlayedFilter playedFilter,
        float starBuffer,
        bool onlyTwoSaber,
        bool secretDifficulty,
        int mapDifficulty,
        SongDurationFilter durationFilter,
        int count)
    {
        RunMapSearchAsync(
            RankingProvider.ScoreSaber,
            secretDifficulty,
            cancellationToken => SSEvaluationManager.FindMapsAsync(
                _platformUserModel,
                playedFilter,
                starBuffer,
                onlyTwoSaber,
                mapDifficulty,
                durationFilter,
                count,
                _config,
                cancellationToken));
    }

    internal void FindBeatSaverMapAsync(BeatSaverSearchRequest request)
    {
        RunMapSearchAsync(RankingProvider.BeatSaver, request.SecretDifficulty,
            token => BeatSaverWebUtil.FindMapAsync(request, token));
    }

    private async void RunMapSearchAsync(
        RankingProvider provider,
        bool secretDifficulty,
        Func<CancellationToken, Task<MapSearchResult>> searchAsync)
    {
        if (_mapSearchInProgress)
        {
            Plugin.Log.Warn($"A {provider.GetDisplayName()} map search is already in progress.");
            return;
        }

        _rankingProvider = provider;
        _mapSearchInProgress = true;
        var generation = _operationGeneration;
        var startedFromPostLevel = _nextSearchFromPostLevel;
        _nextSearchFromPostLevel = false;
        var cancellationSource = new CancellationTokenSource();
        _mapSearchCancellationSource = cancellationSource;
        var showRoulette = false;
        PopupRequest? failurePopup = null;
        string? botDialogueEvent = null;

        try
        {
            using var timeoutSource =
                new CancellationTokenSource(MapSearchTimeoutMilliseconds);
            using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationSource.Token,
                timeoutSource.Token);

            var searchResult = await searchAsync(linkedSource.Token);
            linkedSource.Token.ThrowIfCancellationRequested();

            if (!searchResult.IsSuccess || searchResult.SelectedDifficulty == null)
            {
                botDialogueEvent = BotDialogueEvents.SearchProblem;
                failurePopup = new PopupRequest(
                    "SONG NOT FOUND",
                    searchResult.FailureReason ?? "No suitable song was found.");
                return;
            }

            _selectedMap = searchResult.SelectedDifficulty;
            _rouletteAnimationViewController.Value.SetResult(
                searchResult.SelectedDifficulty,
                secretDifficulty);
            showRoulette = true;
        }
        catch (OperationCanceledException) when (cancellationSource.IsCancellationRequested)
        {
        }
        catch (OperationCanceledException)
        {
            botDialogueEvent = BotDialogueEvents.SearchProblem;
            var serviceName = provider.GetDisplayName();
            Plugin.Log.Error($"{serviceName} map search timed out after 45 seconds.");
            failurePopup = new PopupRequest(
                "SEARCH TIMED OUT",
                $"{serviceName} did not respond within 45 seconds. Check your connection and try again.");
        }
        catch (Exception exception)
        {
            botDialogueEvent = BotDialogueEvents.SearchProblem;
            Plugin.Log.Error($"Unexpected error while finding maps: {exception}");
            failurePopup = new PopupRequest(
                "SONG SEARCH FAILED",
                $"The search stopped because of an unexpected error: {exception.Message}");
        }
        finally
        {
            var wasCanceled = cancellationSource.IsCancellationRequested;

            if (ReferenceEquals(_mapSearchCancellationSource, cancellationSource))
            {
                _mapSearchCancellationSource = null;
                _mapSearchInProgress = false;
                if (provider == RankingProvider.BeatSaver)
                {
                    _beatSaverSelect.Value.SetSearchInProgress(false);
                }
                else if (provider == RankingProvider.ScoreSaber)
                {
                    _scoreSaberSelect.Value.SetSearchInProgress(false);
                    if (!startedFromPostLevel && botDialogueEvent != null)
                    {
                        _scoreSaberSelect.Value.ShowSearchFailureDialogue(
                            botDialogueEvent);
                    }
                }
                else
                {
                    _beatLeaderSelect.Value.SetSearchInProgress(false);
                    if (!startedFromPostLevel && botDialogueEvent != null)
                    {
                        _beatLeaderSelect.Value.ShowSearchFailureDialogue(
                            botDialogueEvent);
                    }
                }
            }

            cancellationSource.Dispose();

            if (showRoulette && !wasCanceled)
            {
                ShowRoulette();
            }
            else if (startedFromPostLevel && !wasCanceled)
            {
                // A native popup presented over the post-level loading controller
                // can become detached when that controller is replaced. Restore a
                // usable destination first, then present the failure dialog.
                ShowRankingSelect(() =>
                {
                    if (generation == _operationGeneration && failurePopup.HasValue)
                    {
                        ShowPopup(failurePopup.Value);
                    }
                });
            }
            else if (failurePopup.HasValue && !wasCanceled)
            {
                ShowPopup(failurePopup.Value);
            }
        }
    }

    private void CancelMapSearch()
    {
        var source = _mapSearchCancellationSource;
        if (source == null) return;
        _mapSearchCancellationSource = null;
        source.Cancel();
        _mapSearchInProgress = false;
        if (_rankingProvider == RankingProvider.BeatSaver)
            _beatSaverSelect.Value.SetSearchInProgress(false);
        else if (_rankingProvider == RankingProvider.ScoreSaber)
            _scoreSaberSelect.Value.SetSearchInProgress(false);
        else
            _beatLeaderSelect.Value.SetSearchInProgress(false);
    }

    private void CancelPendingOperations()
    {
        _operationGeneration++;
        CancelMapSearch();
        var downloadSource = _mapDownloadCancellationSource;
        _mapDownloadCancellationSource = null;
        _mapDownloadInProgress = false;
        downloadSource?.Cancel();
        var levelSource = _levelOpenCancellationSource;
        _levelOpenCancellationSource = null;
        levelSource?.Cancel();
        _launchPromptDetectionActive = false;
        FadeBackInAfterLaunchFailure();
        _playSessionManager.CancelCurrent();
        PostLevelUiState.Instance?.CancelPending();
        _pendingPostLevelResult = null;
        _postLevelFlowReady = false;
        _postLevelPresentationInProgress = false;
        _postLevelCanceled = true;
        _nextSearchFromPostLevel = false;
    }

    internal void CancelLoading()
    {
        if (ReturnFromDebugPreview()) return;
        if (_mainFlowSwitchInProgress || isInTransition) return;
        if (_activeRankingSelect?.isActivated == true)
        {
            CancelPendingOperations();
            return;
        }
        ShowRankingSelect();
    }

    internal static bool IsGameplaySettingsVisible =>
        _activeInstance != null &&
        _activeInstance._gameplaySettingsVisible &&
        ReferenceEquals(_activeInstance._mainFlowCoordinator.childFlowCoordinator, _activeInstance);

    internal void ToggleGameplaySettings()
    {
        if (_mainFlowSwitchInProgress || isInTransition) return;
        if (_gameplaySettingsVisible)
        {
            HideGameplaySettings();
            return;
        }

        _gameplaySetupViewController.Setup(
            true, true, true, false,
            PlayerSettingsPanelController.PlayerSettingsPanelLayout.Singleplayer);
        _gameplaySettingsVisible = true;
        SetLeftScreenViewController(_gameplaySetupViewController, ViewController.AnimationType.In);
    }

    private void HideGameplaySettings(
        ViewController.AnimationType animationType = ViewController.AnimationType.Out)
    {
        if (!_gameplaySettingsVisible) return;
        SetLeftScreenViewController(null, animationType);
        _gameplaySettingsVisible = false;
    }

    internal void ShowPopup(
        string title,
        string message,
        string buttonText = "OK")
    {
        ShowPopup(new PopupRequest(title, message, buttonText));
    }

    private void ShowPopup(PopupRequest popup)
    {
        _popupQueue.Enqueue(popup);
        PresentNextPopup();
    }

    private void PresentNextPopup()
    {
        if (_popupPresented || _popupQueue.Count == 0) return;

        var popup = _popupQueue.Dequeue();
        _popupPresented = true;
        _popupViewController.Init(
            popup.Title,
            popup.Message,
            popup.ButtonText,
            _ => DismissViewController(
                _popupViewController,
                ViewController.AnimationDirection.Vertical,
                () =>
                {
                    _popupPresented = false;
                    PresentNextPopup();
                }));
        PresentViewController(_popupViewController);
    }

    private readonly struct PopupRequest
    {
        internal PopupRequest(string title, string message, string buttonText = "OK")
        {
            Title = title;
            Message = message;
            ButtonText = buttonText;
        }

        internal string Title { get; }
        internal string Message { get; }
        internal string ButtonText { get; }
    }

    internal async Task<MapDownloadOutcome> DownloadMapAsync(
        EvaluatedDifficulty selectedDifficulty,
        CancellationToken cancellationToken = default)
    {
        if (ReturnFromDebugPreview()) return MapDownloadOutcome.Canceled;
        if (_mapDownloadInProgress)
        {
            throw new InvalidOperationException("A BeatLocator map download is already in progress.");
        }

        _mapDownloadInProgress = true;
        using var userSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _mapDownloadCancellationSource = userSource;
        try
        {
            using var timeoutSource =
                new CancellationTokenSource(MapDownloadTimeoutMilliseconds);
            using var cancellationSource = CancellationTokenSource.CreateLinkedTokenSource(
                userSource.Token, timeoutSource.Token);
            var downloaded = await BetterSongSearchDownloadManager.DownloadMapAsync(
                selectedDifficulty.Map,
                cancellationSource.Token);
            cancellationSource.Token.ThrowIfCancellationRequested();

            return downloaded
                ? MapDownloadOutcome.Installed
                : MapDownloadOutcome.AlreadyInstalled;
        }
        catch (OperationCanceledException) when (userSource.IsCancellationRequested)
        {
            Plugin.Log.Info("[Flow] Map download canceled by the player.");
            return MapDownloadOutcome.Canceled;
        }
        catch (OperationCanceledException)
        {
            Plugin.Log.Error("BetterSongSearch map download timed out after 120 seconds.");
            return MapDownloadOutcome.TimedOut;
        }
        catch (Exception exception)
        {
            Plugin.Log.Error($"BetterSongSearch could not download the selected map: {exception}");
            return MapDownloadOutcome.Failed;
        }
        finally
        {
            if (ReferenceEquals(_mapDownloadCancellationSource, userSource))
            {
                _mapDownloadCancellationSource = null;
                _mapDownloadInProgress = false;
            }
        }
    }

    internal bool IsMapInstalled(EvaluatedDifficulty selectedDifficulty)
    {
#if BEATLOCATOR_DEBUG_UI
        if (_debugPreviewActive) return true;
#endif
        try
        {
            return BetterSongSearchDownloadManager.IsMapInstalled(selectedDifficulty.Map);
        }
        catch (Exception exception)
        {
            Plugin.Log.Warn(
                $"Could not check whether the roulette map is already installed: {exception.Message}");
            return false;
        }
    }

    internal async Task<bool> PlayMapAsync(EvaluatedDifficulty selectedDifficulty)
    {
        if (ReturnFromDebugPreview()) return false;
        if (_levelOpenCancellationSource != null || _mainFlowSwitchInProgress) return false;
        using var cancellationSource = new CancellationTokenSource();
        _levelOpenCancellationSource = cancellationSource;
        var generation = _operationGeneration;
        try
        {
            var resolvedLevel = await BeatSaberLevelLauncher.ResolveAsync(
                selectedDifficulty, cancellationSource.Token);
            var key = resolvedLevel.Key;
            var state = new LevelSelectionFlowCoordinator.State(
                SelectLevelCategoryViewController.LevelCategory.All,
                SongCore.Loader.CustomLevelsPack,
                in key,
                resolvedLevel.Level);

            await FadeOutBeforeSoloFlowAsync(resolvedLevel, cancellationSource.Token);
            cancellationSource.Token.ThrowIfCancellationRequested();
            // Solo will activate this same native panel. Finish removal before
            // replacing the flow so two left-screen transitions cannot overlap.
            HideGameplaySettings(ViewController.AnimationType.None);
            _soloFreePlayFlowCoordinator.Setup(state);
            var switched = await StopRouletteAndPresentSoloFlowAsync(
                resolvedLevel,
                selectedDifficulty,
                generation);
            if (!switched)
            {
                FadeBackInAfterLaunchFailure();
            }
            return switched;
        }
        catch (OperationCanceledException)
        {
            if (generation == _operationGeneration) FadeBackInAfterLaunchFailure();
            return false;
        }
        catch (Exception exception)
        {
            if (generation != _operationGeneration) return false;
            FadeBackInAfterLaunchFailure();
            Plugin.Log.Error($"Could not start the selected Beat Saber level: {exception}");
            return false;
        }
        finally
        {
            if (ReferenceEquals(_levelOpenCancellationSource, cancellationSource))
                _levelOpenCancellationSource = null;
        }
    }

    internal async Task<bool> OpenInSoloAsync(EvaluatedDifficulty? selection = null)
    {
        if (ReturnFromDebugPreview()) return false;
        selection ??= _selectedMap ?? _playSessionManager.LastSelection;
        if (_levelOpenCancellationSource != null || _mainFlowSwitchInProgress) return false;
        CancelPendingOperations();
        using var source = new CancellationTokenSource();
        _levelOpenCancellationSource = source;
        try
        {
            BeatSaberLevelLauncher.ResolvedLevel? resolved = null;
            if (selection != null)
            {
                var outcome = await DownloadMapAsync(selection, source.Token);
                source.Token.ThrowIfCancellationRequested();
                if (outcome != MapDownloadOutcome.Installed &&
                    outcome != MapDownloadOutcome.AlreadyInstalled)
                    throw new InvalidOperationException("The selected map could not be downloaded.");
                resolved = await BeatSaberLevelLauncher.ResolveAsync(selection, source.Token);
                var key = resolved.Key;
                _soloFreePlayFlowCoordinator.Setup(new LevelSelectionFlowCoordinator.State(
                    SelectLevelCategoryViewController.LevelCategory.All,
                    SongCore.Loader.CustomLevelsPack, in key, resolved.Level));
            }
            source.Token.ThrowIfCancellationRequested();
            HideGameplaySettings(ViewController.AnimationType.None);
            Task selectionTask = Task.CompletedTask;
            var switched = await SwitchMainChildFlowAsync(
                this, _soloFreePlayFlowCoordinator,
                () =>
                {
                    if (resolved != null)
                        selectionTask = BeatSaberLevelLauncher.SelectDifficultyAsync(
                            _soloFreePlayFlowCoordinator, resolved, source.Token);
                },
                "open map in Solo");
            if (!switched) return false;
            await selectionTask;
            Plugin.Log.Info("[Flow] Opened Solo without launching a roulette session.");
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception exception)
        {
            Plugin.Log.Error($"[Flow] Could not open Solo: {exception}");
            if (ReferenceEquals(_mainFlowCoordinator.childFlowCoordinator, this))
                ShowPopup("SOLO UNAVAILABLE", exception.Message);
            return false;
        }
        finally
        {
            if (ReferenceEquals(_levelOpenCancellationSource, source))
                _levelOpenCancellationSource = null;
        }
    }

    private Task<bool> StopRouletteAndPresentSoloFlowAsync(
        BeatSaberLevelLauncher.ResolvedLevel resolvedLevel,
        EvaluatedDifficulty selectedDifficulty,
        int generation)
    {
        _postLevelFlowReady = false;
        _postLevelPresentationInProgress = false;
        _pendingPostLevelResult = null;
        _postLevelRetrySelection = null;
        return SwitchMainChildFlowAsync(
            this,
            _soloFreePlayFlowCoordinator,
            () => SelectDifficultyAndPressPlayAsync(resolvedLevel, selectedDifficulty, generation),
            "roulette launch");
    }

    private async Task<bool> SwitchMainChildFlowAsync(
        FlowCoordinator expectedCurrent,
        FlowCoordinator? next,
        Action? nextPresented,
        string operation)
    {
        if (_mainFlowSwitchInProgress)
        {
            Plugin.Log.Error(
                $"[Flow] Refused {operation}: another BeatLocator main-flow switch is active.");
            return false;
        }

        _mainFlowSwitchInProgress = true;
        var generation = ++_mainFlowSwitchGeneration;
        try
        {
            var stableDeadline = DateTimeOffset.UtcNow.AddMilliseconds(
                MainFlowStabilityTimeoutMilliseconds);
            var waitedForActivation = false;
            while (_mainFlowCoordinator.isInTransition ||
                   expectedCurrent.isInTransition ||
                   !expectedCurrent.isActivated)
            {
                if (!ReferenceEquals(
                        _mainFlowCoordinator.childFlowCoordinator,
                        expectedCurrent))
                {
                    LogUnexpectedMainChild(operation, expectedCurrent);
                    return false;
                }

                waitedForActivation |= !expectedCurrent.isActivated;
                if (DateTimeOffset.UtcNow >= stableDeadline)
                {
                    Plugin.Log.Error(
                        $"[Flow] Refused {operation}: the current main flow did not " +
                        $"become active and stable within " +
                        $"{MainFlowStabilityTimeoutMilliseconds / 1000:0} seconds.");
                    return false;
                }

                await Task.Yield();
            }

            if (waitedForActivation)
            {
                Plugin.Log.Info(
                    $"[Flow] {expectedCurrent.GetType().Name} reactivated; " +
                    $"continuing {operation}.");
            }

            if (!ReferenceEquals(
                    _mainFlowCoordinator.childFlowCoordinator,
                    expectedCurrent) ||
                !expectedCurrent.isActivated)
            {
                LogUnexpectedMainChild(operation, expectedCurrent);
                return false;
            }

            var completionSource = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            Plugin.Log.Info(
                $"[Flow] Switching main child for {operation}: " +
                $"{expectedCurrent.GetType().Name} -> " +
                $"{next?.GetType().Name ?? "<main menu>"} (generation {generation}).");

            if (next != null)
            {
                if (ReplaceChildFlowCoordinatorMethod == null)
                {
                    throw new MissingMethodException(
                        nameof(FlowCoordinator),
                        "ReplaceChildFlowCoordinator");
                }

                Plugin.Log.Info(
                    $"[Flow] Using atomic child replacement for {operation}.");
                Action replacementFinished = () =>
                {
                    if (generation != _mainFlowSwitchGeneration)
                    {
                        completionSource.TrySetResult(false);
                        return;
                    }

                    if (!ReferenceEquals(
                            _mainFlowCoordinator.childFlowCoordinator,
                            next))
                    {
                        Plugin.Log.Error(
                            $"[Flow] Refused to finish {operation}: the atomic replacement " +
                            "did not leave the requested child active.");
                        completionSource.TrySetResult(false);
                        return;
                    }

                    try
                    {
                        nextPresented?.Invoke();
                        completionSource.TrySetResult(true);
                    }
                    catch (Exception exception)
                    {
                        completionSource.TrySetException(exception);
                    }
                };

                ReplaceChildFlowCoordinatorMethod.Invoke(
                    _mainFlowCoordinator,
                    new object[]
                    {
                        next,
                        replacementFinished,
                        ViewController.AnimationDirection.Horizontal,
                        false
                    });
            }
            else
            {
                _mainFlowCoordinator.DismissFlowCoordinator(
                    expectedCurrent,
                    ViewController.AnimationDirection.Horizontal,
                    () =>
                    {
                        if (generation != _mainFlowSwitchGeneration)
                        {
                            completionSource.TrySetResult(false);
                            return;
                        }

                        if (_mainFlowCoordinator.childFlowCoordinator != null)
                        {
                            Plugin.Log.Error(
                                $"[Flow] Refused to finish {operation}: another flow took " +
                                "ownership after the expected child was dismissed.");
                            completionSource.TrySetResult(false);
                            return;
                        }

                        completionSource.TrySetResult(true);
                    },
                    false);
            }

            var timeoutTask = Task.Delay(MainFlowSwitchTimeoutMilliseconds);
            if (await Task.WhenAny(completionSource.Task, timeoutTask) != completionSource.Task)
            {
                _mainFlowSwitchGeneration++;
                Plugin.Log.Error(
                    $"[Flow] {operation} did not complete within " +
                    $"{MainFlowSwitchTimeoutMilliseconds / 1000:0} seconds; " +
                    "late callbacks will be ignored.");
                return false;
            }

            return await completionSource.Task;
        }
        catch (Exception exception)
        {
            Plugin.Log.Error($"[Flow] Could not complete {operation}: {exception}");
            return false;
        }
        finally
        {
            _mainFlowSwitchInProgress = false;
        }
    }

    private void LogUnexpectedMainChild(string operation, FlowCoordinator expectedCurrent)
    {
        var actual = _mainFlowCoordinator.childFlowCoordinator;
        Plugin.Log.Error(
            $"[Flow] Refused {operation}: expected " +
            $"{expectedCurrent.GetType().Name}, actual " +
            $"{actual?.GetType().Name ?? "<none>"}, " +
            $"mainTransition={_mainFlowCoordinator.isInTransition}, " +
            $"expectedTransition={expectedCurrent.isInTransition}, " +
            $"expectedActive={expectedCurrent.isActivated}.");
    }

    private async void SelectDifficultyAndPressPlayAsync(
        BeatSaberLevelLauncher.ResolvedLevel resolvedLevel,
        EvaluatedDifficulty selectedDifficulty,
        int generation)
    {
        var sessionArmed = false;
        try
        {
            if (generation != _operationGeneration) return;
            await BeatSaberLevelLauncher.SelectDifficultyAsync(
                _soloFreePlayFlowCoordinator,
                resolvedLevel);
            if (generation != _operationGeneration) return;
            _postLevelCanceled = false;
            _playSessionManager.Begin(
                _rankingProvider,
                selectedDifficulty,
                resolvedLevel.Key);
            sessionArmed = true;
            _launchPromptDetectionActive = true;
            PressSoloPlayButton();
        }
        catch (Exception exception)
        {
            if (generation != _operationGeneration) return;
            _launchPromptDetectionActive = false;
            if (sessionArmed)
            {
                _playSessionManager.CancelCurrent();
            }
            FadeBackInAfterLaunchFailure();
            Plugin.Log.Error($"Could not select the requested difficulty: {exception}");
        }
    }

    private void PressSoloPlayButton()
    {
        var playMethod = typeof(SinglePlayerLevelSelectionFlowCoordinator).GetMethod(
            "ActionButtonWasPressed",
            BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new MissingMethodException(
                nameof(SinglePlayerLevelSelectionFlowCoordinator),
                "ActionButtonWasPressed");

        // Use the same handler as the real Play button so 90/360 degree prompts
        // and the player's current modifiers/settings behave normally.
        playMethod.Invoke(_soloFreePlayFlowCoordinator, null);
    }

    internal static void RevealLaunchPrompt(
        SinglePlayerLevelSelectionFlowCoordinator flowCoordinator,
        ViewController newViewController)
    {
        var instance = _activeInstance;
        if (instance == null || !instance._launchPromptDetectionActive ||
            !ReferenceEquals(flowCoordinator, instance._soloFreePlayFlowCoordinator))
        {
            return;
        }

        // Heck and other pre-play screens can defer gameplay until the player
        // answers. Reveal their UI without answering or restarting the level.
        instance._launchPromptDetectionActive = false;
        Plugin.Log.Info(
            $"[Flow] Revealing roulette launch prompt: {newViewController.GetType().Name}.");
        instance.FadeBackInAfterLaunchFailure();
    }

    internal static void ReleaseLaunchFadeForGameplay()
    {
        var instance = _activeInstance;
        if (instance == null || !instance._launchPromptDetectionActive) return;

        // The actual scene launch owns the fade from this point onward.
        instance._launchPromptDetectionActive = false;
        instance._launchFadeActive = false;
    }

    private async Task FadeOutBeforeSoloFlowAsync(
        BeatSaberLevelLauncher.ResolvedLevel resolvedLevel,
        CancellationToken cancellationToken)
    {
        _launchPromptDetectionActive = false;
        if (_fadeInOutController == null || RequiresMovementPrompt(resolvedLevel.Key))
        {
            return;
        }

        var fadeOutMethod = _fadeInOutController.GetType().GetMethod(
            "FadeOut",
            BindingFlags.Public | BindingFlags.Instance,
            null,
            new[] { typeof(float), typeof(Action) },
            null)
            ?? throw new MissingMethodException(
                _fadeInOutController.GetType().Name,
                "FadeOut(float, Action)");
        var completionSource = new TaskCompletionSource<bool>();
        using var registration = cancellationToken.Register(
            () => completionSource.TrySetCanceled());
        _launchFadeActive = true;
        fadeOutMethod.Invoke(
            _fadeInOutController,
            new object[]
            {
                LaunchFadeDurationSeconds,
                new Action(() => completionSource.TrySetResult(true))
            });
        await completionSource.Task;
    }

    private void FadeBackInAfterLaunchFailure()
    {
        if (!_launchFadeActive || _fadeInOutController == null) return;

        _launchFadeActive = false;
        try
        {
            var fadeInMethod = _fadeInOutController.GetType().GetMethod(
                "FadeIn",
                BindingFlags.Public | BindingFlags.Instance,
                null,
                new[] { typeof(float) },
                null)
                ?? throw new MissingMethodException(
                    _fadeInOutController.GetType().Name,
                    "FadeIn(float)");
            fadeInMethod.Invoke(
                _fadeInOutController,
                new object[] { LaunchFadeDurationSeconds });
        }
        catch (Exception exception)
        {
            Plugin.Log.Error($"Could not restore menu visibility during roulette launch: {exception}");
        }
    }

    private static bool RequiresMovementPrompt(BeatmapKey key)
    {
        var characteristic = key.beatmapCharacteristic?.serializedName ?? string.Empty;
        return characteristic.StartsWith("90", StringComparison.OrdinalIgnoreCase) ||
               characteristic.StartsWith("360", StringComparison.OrdinalIgnoreCase);
    }

    internal async void Exit()
    {
#if BEATLOCATOR_DEBUG_UI
        _debugPreviewActive = false;
#endif
        CancelPendingOperations();
        HideGameplaySettings(ViewController.AnimationType.None);
        await SwitchMainChildFlowAsync(
            this,
            null,
            null,
            "BeatLocator menu exit");
    }

    protected override void DidActivate(
        bool firstActivation,
        bool addedToHierarchy,
        bool screenSystemEnabling)
    {
        DimMenuLights();
        if (firstActivation)
        {
            ProvideInitialViewControllers(_selectViewController.Value);
        }

        _providerPrewarmCoroutine ??= StartCoroutine(PrewarmProviderViews());
    }

    private IEnumerator PrewarmProviderViews()
    {
        yield return null;
        while (_mainFlowCoordinator.isInTransition || isInTransition)
        {
            yield return null;
        }

        // Spread first-time BSML parsing over separate frames after Select is
        // visible, so it cannot consume either provider's entrance animation.
        yield return null;
        _beatLeaderSelect.Value.PrepareForFirstPresentation();
        yield return null;
        _scoreSaberSelect.Value.PrepareForFirstPresentation();
        yield return null;
        _beatSaverSelect.Value.PrepareForFirstPresentation();
        _providerPrewarmCoroutine = null;
    }

    private void StopProviderPrewarm()
    {
        if (_providerPrewarmCoroutine == null) return;

        StopCoroutine(_providerPrewarmCoroutine);
        _providerPrewarmCoroutine = null;
    }

    protected override void DidDeactivate(
        bool removedFromHierarchy,
        bool screenSystemDisabling)
    {
        StopProviderPrewarm();
        if (_providerOpenCoroutine != null)
        {
            StopCoroutine(_providerOpenCoroutine);
            _providerOpenCoroutine = null;
        }
        if (_roulettePrewarmCoroutine != null)
        {
            StopCoroutine(_roulettePrewarmCoroutine);
            _roulettePrewarmCoroutine = null;
        }
        _providerTransitionPending = false;
        RestoreMenuLights();
    }

    private void DimMenuLights()
    {
        if (_menuLightsDimmed) return;

        _menuLightsDimmed = true;
        _menuLightsManager.SetAlphaMultiplier(
            MenuLightsDimAlphaMultiplier,
            animated: true,
            duration: MenuLightsTransitionDurationSeconds);
        Plugin.Log.Debug(
            $"Menu lights dimmed to {MenuLightsDimAlphaMultiplier:0.00} " +
            $"for BeatLocator over {MenuLightsTransitionDurationSeconds:0.00}s.");
    }

    private void RestoreMenuLights()
    {
        if (!_menuLightsDimmed) return;

        _menuLightsDimmed = false;
        _menuLightsManager.SetAlphaMultiplier(
            1f,
            animated: true,
            duration: MenuLightsTransitionDurationSeconds);
        Plugin.Log.Debug(
            $"Menu lights restored over " +
            $"{MenuLightsTransitionDurationSeconds:0.00}s.");
    }

    protected override void BackButtonWasPressed(ViewController topViewController)
    {
        if (_mainFlowSwitchInProgress) return;
        if (_gameplaySettingsVisible)
        {
            HideGameplaySettings();
            return;
        }
        if (ReturnFromDebugPreview()) return;
#if BEATLOCATOR_DEBUG_UI
        if (topViewController is DebugUiViewController)
        {
            ShowSelect();
            return;
        }
#endif
        if (_activeRankingSelect != null &&
            topViewController == _activeRankingSelect)
        {
            ShowSelect();
            return;
        }

        if (topViewController is RouletteAnimationViewController)
        {
            CancelLoading();
            return;
        }

        if (topViewController is PpResultViewController)
        {
            ShowRankingSelect();
            return;
        }

        if (topViewController is PostLevelLoadingViewController)
        {
            CancelLoading();
            return;
        }

        if (topViewController is PostLevelTerminalViewController)
        {
            ShowRankingSelect();
            return;
        }

        Exit();
    }
}
