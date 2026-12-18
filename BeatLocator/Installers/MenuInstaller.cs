using Zenject;
using BeatLocator.Menu;
using BeatLocator.Settings;
using BeatLocator.Dialogue;

namespace BeatLocator.Installers;

internal class MenuInstaller : Installer
{
    public override void InstallBindings()
    {
        Container.BindInterfacesTo<SettingsMenuManager>().AsSingle();
        Container.BindInterfacesTo<MenuManager>().AsSingle();
        Container.Bind<RankingSearchPreferences>().AsSingle();
        Container.Bind<BotDialogueService>().AsSingle();

        // This will create a single instance of SettingsMenu, and lets it be injected into other types
        Container.Bind<SettingsMenu>().AsSingle();

        Container.Bind<BeatLocatorFlowCoordinator>()
            .FromNewComponentOnNewGameObject()
            .AsSingle();

        Container.Bind<SelectViewController>()
            .FromNewComponentAsViewController()
            .AsSingle();
#if BEATLOCATOR_DEBUG_UI // TODO: have to rework the debug ui thing
        Container.Bind<DebugUiViewController>()
            .FromNewComponentAsViewController()
            .AsSingle();
#endif
        Container.Bind<BeatLeaderSelect>()
            .FromNewComponentAsViewController()
            .AsSingle();

        Container.Bind<ScoreSaberSelect>()
            .FromNewComponentAsViewController()
            .AsSingle();

        Container.Bind<BeatSaverSelect>()
            .FromNewComponentAsViewController()
            .AsSingle();

        Container.Bind<RouletteAnimationViewController>()
            .FromNewComponentAsViewController()
            .AsSingle();

        Container.Bind<PpResultViewController>()
            .FromNewComponentAsViewController()
            .AsSingle();

        Container.Bind<PostLevelLoadingViewController>()
            .FromNewComponentAsViewController()
            .AsSingle();

        Container.Bind<PostLevelTerminalViewController>()
            .FromNewComponentAsViewController()
            .AsSingle();

        Container.BindInterfacesTo<PostLevelMenuPresenter>().AsSingle();
    }
}
