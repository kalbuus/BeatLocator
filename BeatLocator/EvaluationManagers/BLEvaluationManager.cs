using System.Threading;
using System.Threading.Tasks;
using BeatLocator.Settings;
using BeatLocator.WebUtils;
using UnityEngine;

namespace BeatLocator.EvaluationManagers;

/// <summary>
/// BeatLeader-specific recommendation pipeline. BeatLeader API filters and the
/// pass/tech balance formula live here so they can evolve independently.
/// </summary>
internal static class BLEvaluationManager
{
    internal static Task<MapSearchResult> FindMapsAsync(
        bool played,
        float starBuffer,
        bool onlyTwoSaber,
        int mapBalance,
        int mapDifficulty,
        SongDurationFilter durationFilter,
        int count,
        PluginConfig config,
        CancellationToken cancellationToken = default,
        GameplayModifiers.SongSpeed songSpeed = GameplayModifiers.SongSpeed.Normal)
    {
        var speed = songSpeed switch
        {
            GameplayModifiers.SongSpeed.Faster => "FS", GameplayModifiers.SongSpeed.SuperFast => "SF",
            GameplayModifiers.SongSpeed.Slower => "SS", _ => string.Empty
        };
        return RecommendationEngine.FindMapsAsync(
            RankingProvider.BeatLeader,
            mapDifficulty,
            starBuffer,
            "difficulty, balance, duration, or played-map settings",
            config,
            loadScoresAsync: token => BLWebUtil.FetchCurrentUserScoresAsync(
                RecommendationEngine.ProfilePlayNumber,
                token),
            loadMapsAsync: (expectedStars, currentStarBuffer, token) =>
                BLWebUtil.FindMapAsync(
                    expectedStars,
                    played,
                    currentStarBuffer,
                    onlyTwoSaber,
                    mapBalance,
                    mapDifficulty,
                    durationFilter,
                    count,
                    token, speed),
            scoreDifficulty: (_, difficulty, expectedStars, _) =>
                difficulty is BeatLeaderRatedDifficulty bl
                    ? CalculateDifficultyScore(bl, mapBalance, expectedStars)
                    : 0f,
            filterCandidateAsync: null,
            samplesPerStarBuffer: 2,
            cancellationToken,
            loadChallengeCatalogueAsync: (minimum, maximum, token) => BLWebUtil.FindMapAsync(
                minimum, played, maximum, onlyTwoSaber, mapBalance, 4, durationFilter,
                count, token, speed, challengeCatalogue: true));
    }

    private static float CalculateDifficultyScore(
        BeatLeaderRatedDifficulty difficulty,
        int mapBalance, // TODO: change for an enum
        float expectedStars)
    {
        if (!BeatLeaderCandidateRules.IsRanked(difficulty))
            return 0f;

        if (difficulty is not
            {
                PassRating: { } pass,
                TechRating: { } tech
            })
            return 0f;

        if (tech + pass <= 0f) return 0f;

        var style = (tech - pass) / (tech + pass);
        var stylePoints = CalculateStylePoints(style, mapBalance);

        if (stylePoints == 0f) return 0f;

        var difficultyPoints = RecommendationEngine.CalculateDifficultyPoints(
            difficulty, expectedStars);

        var suitability = RecommendationEngine.GetProfileSuitability(
            RankingProvider.BeatLeader, difficulty, expectedStars);

        return (0.6f * stylePoints + 0.4f * difficultyPoints) * suitability;
    }

    private static float CalculateStylePoints(float style, int mapBalance)
    {
        var stylePoints = mapBalance switch
        {
            0 => style switch
            {
                >= 0.5f => 1f,
                > 0f => style / 0.5f,
                _ => 0f
            },
            1 => style switch
            {
                >= 0.3f => 1f,
                >= 0f => 0.5f + style / 0.3f * 0.5f,
                > -0.1f => (1f + style / 0.1f) * 0.25f,
                _ => 0f
            },
            2 => Mathf.Clamp01(1f - Mathf.Abs(style) / 0.15f),
            3 => style switch
            {
                <= -0.3f => 1f,
                <= 0f => 0.5f + -style / 0.3f * 0.5f,
                < 0.1f => (1f - style / 0.1f) * 0.25f,
                _ => 0f
            },
            4 => style switch
            {
                <= -0.5f => 1f,
                < 0f => -style / 0.5f,
                _ => 0f
            },
            _ => 0f
        };

        return Mathf.Clamp01(stylePoints);
    }
}
