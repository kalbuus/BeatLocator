using BeatLocator.EvaluationManagers;

namespace BeatLocator.PostLevel;

/// <summary>Native result validation and raw accuracy, shared by immediate recommendation learning.</summary>
internal static class LocalSkillObservation
{
    internal static bool TryRead(
        StandardLevelScenesTransitionSetupDataSO transition,
        LevelCompletionResults results,
        RankingProvider provider,
        RecommendationDifficulty difficulty,
        out float accuracy,
        out string speed)
    {
        accuracy = 0;
        speed = string.Empty;

        if (transition.practiceSettings != null) return false;

        if (results is not
            {
                invalidated: false,
                levelEndAction: LevelCompletionResults.LevelEndAction.None,
                levelEndStateType: LevelCompletionResults.LevelEndStateType.Cleared
            })
            return false;

        if (results.gameplayModifiers is not
            {
                noFailOn0Energy: false,
                zenMode: false,
                noArrows: false,
                noBombs: false,
                proMode: false,
                smallCubes: false,
                enabledObstacleType: GameplayModifiers.EnabledObstacleType.All
            } mods)
            return false;

        speed = mods.songSpeed switch // TODO: make a method for this
        {
            GameplayModifiers.SongSpeed.Faster => "FS",
            GameplayModifiers.SongSpeed.SuperFast => "SF",
            GameplayModifiers.SongSpeed.Slower => "SS",
            _ => string.Empty
        };

        if (provider == RankingProvider.ScoreSaber && speed.Length > 0)
            return false;

        var maximum = transition.transformedBeatmapData == null
            ? difficulty.MaxScore
            : ScoreModel.ComputeMaxMultipliedScoreForBeatmap(
                transition.transformedBeatmapData);

        if (maximum is null or <= 0) return false;

        accuracy = results.multipliedScore / (float)maximum.Value;

        return accuracy is > 0 and <= 1;
    }
}
