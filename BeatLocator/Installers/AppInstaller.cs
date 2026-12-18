using Zenject;
using BeatLocator.Settings;
using BeatLocator.PostLevel;
using BeatLocator.Dialogue;

namespace BeatLocator.Installers;

internal class AppInstaller : Installer
{
    private readonly PluginConfig pluginConfig;

    public AppInstaller(PluginConfig pluginConfig)
    {
        this.pluginConfig = pluginConfig;
    }

    public override void InstallBindings()
    {
        // PluginConfig Singleton
        Container.BindInstance(pluginConfig).AsSingle();

        // Apply saved settings once on startup and expose the same coordinator
        // to the Mod Settings UI for later Apply/OK presses.
        Container.BindInterfacesAndSelfTo<SettingsApplicator>().AsSingle();
        Container.Bind<ISettingsApplier>().To<BeatLocatorSettingsApplier>().AsSingle();
        Container.Bind<BotDialogueSessionState>().AsSingle(); // TODO: needs reworking

        // Post-level tracking is app-scoped so the armed roulette session survives
        // the Menu -> Gameplay -> Menu scene transition.
        Container.BindInterfacesAndSelfTo<BeatLeaderUploadObserver>().AsSingle(); // Maybe there is a better way of doing it?
        Container.Bind<PostLevelPpResolver>().AsSingle();
        Container.Bind<PostLevelUiState>().AsSingle();
        Container.Bind<RoulettePlaySessionManager>().AsSingle();
        Container.BindInterfacesAndSelfTo<RouletteLevelCompletionTracker>().AsSingle();
    }
}
