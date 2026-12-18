using System.Runtime.CompilerServices;
using IPA.Config.Stores;

[assembly: InternalsVisibleTo(GeneratedStore.AssemblyVisibilityTarget)]

namespace BeatLocator;

internal class PluginConfig
{
    // Speed of the roulette animation
    public virtual float SpeedAnimationValue { get; set; } = 1f;

    // Should "End Me" difficulty kill a player
    public virtual bool isEndMePossible { get; set; } = true;

    // Shared search-screen values for every ranking provider. The legacy
    // BeatLeader prefix is retained so existing config files keep their values.
    // TODO: Separate bl and ss
    public virtual int BeatLeaderDifficultySelection { get; set; } = 0;

    public virtual int BeatLeaderBalanceSelection { get; set; } = 0;

    public virtual bool BeatLeaderPlayedEnabled { get; set; } = false;

    public virtual bool BeatLeaderTwoSaberEnabled { get; set; } = false;

    public virtual bool BeatLeaderSecretDifficultyEnabled { get; set; } = false;

    public virtual bool BeatLeaderBotSpeechEnabled { get; set; } = true;

    public virtual int DurationSelection { get; set; } = 0;

    public virtual int ScoreSaberPlayedSelection { get; set; } = 0;

    public virtual int BeatSaverNpsSelection { get; set; } = 3;
    public virtual int BeatSaverNjsSelection { get; set; } = 0;
    public virtual int BeatSaverStyleSelection { get; set; } = 0;
    public virtual int BeatSaverDurationSelection { get; set; } = 0;
    public virtual int BeatSaverQualitySelection { get; set; } = 1;
    public virtual bool BeatSaverStandardOnly { get; set; } = true;
    public virtual bool BeatSaverSecretDifficulty { get; set; } = false;

    /*
    /// <summary>
    /// This is called whenever BSIPA reads the config from disk (including when file changes are detected).
    /// </summary>
    public virtual void OnReload() { }

    /// <summary>
    /// Call this to force BSIPA to update the config file. This is also called by BSIPA if it detects the file was modified.
    /// </summary>
    public virtual void Changed() { }

    /// <summary>
    /// Call this to have BSIPA copy the values from <paramref name="other"/> into this config.
    /// </summary>
    public virtual void CopyFrom(PluginConfig other) { }
    */
}
