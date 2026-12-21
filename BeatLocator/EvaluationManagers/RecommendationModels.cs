using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace BeatLocator.EvaluationManagers;

/// <summary>
/// Provider-neutral data returned by BeatLeader and ScoreSaber adapters.
/// </summary>
internal sealed class PlayerScoreEntry
{
    [JsonProperty("id")]
    public long Id { get; set; }
    [JsonProperty("modifiers")]
    public string Modifiers { get; set; } = string.Empty;
    [JsonIgnore]
    public bool Failed { get; set; }
    [JsonIgnore]
    public bool Local { get; set; }
    [JsonProperty("accuracy")]
    public float Accuracy { get; set; }

    [JsonProperty("timepost")]
    public int Timepost { get; set; }

    [JsonProperty("leaderboard")]
    public ScoreLeaderboard? Leaderboard { get; set; }
    
    internal static PlayerScoreEntry CreateLocal(
        long runId,
        string? hash,
        RatedDifficulty difficulty,
        float accuracy,
        string modifiers,
        DateTimeOffset now)
    {
        return new PlayerScoreEntry
        {
            Id = -runId,
            Accuracy = accuracy,
            Modifiers = modifiers,
            Local = true,
            Timepost = checked((int)now.ToUnixTimeSeconds()),
            Leaderboard = new ScoreLeaderboard
            {
                Song = new ScoreSong { Hash = hash },
                Difficulty = difficulty
            }
        };
    }
}

internal sealed class ScoreLeaderboard
{
    [JsonProperty("id")]
    public string? Id { get; set; }
    [JsonProperty("song")]
    public ScoreSong? Song { get; set; }
    [JsonProperty("difficulty")]
    public RatedDifficulty? Difficulty { get; set; }
}

internal sealed class ScoreSong
{
    [JsonProperty("hash")]
    public string? Hash { get; set; }
}

internal sealed class RecommendationMap
{
    [JsonProperty("id")]
    public string? Id { get; set; }

    [JsonProperty("hash")]
    public string? Hash { get; set; }

    [JsonProperty("name")]
    public string? Name { get; set; }

    [JsonProperty("subName")]
    public string? SubName { get; set; }

    [JsonProperty("author")]
    public string? Author { get; set; }

    [JsonProperty("mapper")]
    public string? Mapper { get; set; }

    [JsonProperty("coverImage")]
    public string? CoverImage { get; set; }

    [JsonProperty("fullCoverImage")]
    public string? FullCoverImage { get; set; }

    [JsonProperty("downloadUrl")]
    public string? DownloadUrl { get; set; }

    [JsonProperty("duration")]
    public int? Duration { get; set; }
    
    [JsonProperty("difficulties")]
    public List<RecommendationDifficulty>? Difficulties { get; set; }
}

internal abstract class RecommendationDifficulty
{
    [JsonProperty("difficultyName")]
    public string? DifficultyName { get; set; }
    [JsonProperty("modeName")]
    public string? ModeName { get; set; }
    
    [JsonProperty("maxScore")]
    public int? MaxScore { get; set; }
}

internal sealed class BeatSaverDifficulty(float nps, float njs, string styleEvidence) : RecommendationDifficulty
{
    [JsonIgnore]
    public float Nps { get; } = nps;
    [JsonIgnore]
    public float Njs { get; } = njs;
    [JsonIgnore]
    internal string StyleEvidence { get; } = styleEvidence;
}

internal abstract class RatedDifficulty : RecommendationDifficulty
{
    [JsonProperty("stars")]
    public float? RawStars { get; set; }
    
    [JsonIgnore]
    internal virtual float? Stars => RawStars;
}

internal sealed class BeatLeaderRatedDifficulty : RatedDifficulty
{
    [JsonProperty("status")]
    public int? Status { get; set; }
    
    [JsonProperty("accRating")]
    public float? RawAccRating { get; set; }

    [JsonProperty("passRating")]
    public float? RawPassRating { get; set; }

    [JsonProperty("techRating")]
    public float? RawTechRating { get; set; }
    
    private float? GetRating(string name, float? rawRating)
    {
        if (string.IsNullOrEmpty(EvaluationSpeed))
            return rawRating;

        var key = $"{EvaluationSpeed.ToLowerInvariant()}{name}";

        if (ModifiersRating == null ||
            !ModifiersRating.TryGetValue(key, out var rating))
            return null;

        return rating > 0 && !float.IsInfinity(rating)
            ? rating
            : null;
    }
    
    [JsonIgnore]
    internal override float? Stars => GetRating("Stars", RawStars);

    [JsonIgnore]
    internal float? AccRating => GetRating("AccRating", RawAccRating);

    [JsonIgnore]
    internal float? PassRating => GetRating("PassRating", RawPassRating);

    [JsonIgnore]
    internal float? TechRating => GetRating("TechRating", RawTechRating);
    
    [JsonProperty("modifiersRating")]
    public Dictionary<string, float>? ModifiersRating { get; set; }
    
    [JsonIgnore]
    internal string EvaluationSpeed { get; set; } = string.Empty;
}

internal sealed class BeatLeaderDifficultyConverter
    : CustomCreationConverter<RecommendationDifficulty>
{
    public override RecommendationDifficulty Create(Type objectType)
        => new BeatLeaderRatedDifficulty();

    public override bool CanConvert(Type objectType)
        => objectType == typeof(RecommendationDifficulty)
           || objectType == typeof(RatedDifficulty);
}

internal sealed class ScoreSaberRatedDifficulty(int difficultyId, int? realmId = null) : RatedDifficulty
{
    [JsonIgnore]
    public int DifficultyId { get; } = difficultyId;

    [JsonIgnore]
    public int? RealmId { get; } = realmId;
}
