using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using BeatLocator.EvaluationManagers;
using BeatLocator.Settings;
using Newtonsoft.Json.Linq;

namespace BeatLocator.WebUtils;

internal static class BeatSaverWebUtil
{
    private const string Api = "https://api.beatsaver.com/search/text/";
    private const int PageSize = 20;
    private const int MaximumSamplePages = 8;
    private static readonly Random Random = new Random();
    private static readonly HttpClient Client = CreateClient();
    private static readonly object CacheLock = new object();
    private static readonly Dictionary<string, SearchPages> PageCaches = new Dictionary<string, SearchPages>();

    private sealed class SearchPages
    {
        internal DateTime CreatedAt = DateTime.UtcNow;
        internal readonly Dictionary<int, JObject> Pages = new Dictionary<int, JObject>();
        internal int PageCount;
    }
    private static readonly string[] UnsupportedMods = { "me", "ne", "vivify", "chroma", "cinema" };
    private static readonly HashSet<string> PlayableModes = new HashSet<string>(StringComparer.Ordinal)
    {
        "Standard", "OneSaber", "NoArrows", "90Degree", "360Degree", "Lawless", "Legacy"
    };

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("BeatLocator/0.1 (BeatSaver search)");
        return client;
    }

    internal static async Task<MapSearchResult> FindMapAsync(
        BeatSaverSearchRequest request, CancellationToken cancellationToken)
    {
        var query = BuildQuery(request);
        cancellationToken.ThrowIfCancellationRequested();
        SearchPages cache;
        lock (CacheLock)
        {
            if (!PageCaches.TryGetValue(query, out cache!) ||
                DateTime.UtcNow - cache.CreatedAt > TimeSpan.FromMinutes(5))
            {
                if (PageCaches.Count >= 8)
                    PageCaches.Remove(PageCaches.OrderBy(entry => entry.Value.CreatedAt).First().Key);
                PageCaches[query] = cache = new SearchPages();
            }
        }
        if (cache.PageCount == 0)
        {
            var first = await FetchAsync(0, query, cancellationToken);
            lock (CacheLock)
            {
                cache.Pages[0] = first;
                cache.PageCount = Math.Max(1, (int?)first["info"]?["pages"] ?? 1);
            }
        }
        var candidates = new Dictionary<string, EvaluatedDifficulty>(StringComparer.OrdinalIgnoreCase);
        void AddCandidates(JObject response)
        {
            foreach (var document in response["docs"]?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
            {
                var candidate = EvaluateMap(document, request);
                if (candidate != null && !RecommendationEngine.IsInSessionHistory(candidate.Map))
                {
                    candidates[candidate.Map.Hash!] = candidate;
                }
            }
        }
        List<JObject> cachedPages;
        lock (CacheLock) cachedPages = cache.Pages.Values.ToList();
        foreach (var response in cachedPages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AddCandidates(response);
        }
        // Low-NPS map searches include many spreads whose only slow chart is
        // an accuracy downmap or even a lightshow. Inspect more of this sparse
        // pool, reusing pages across Next/retry instead of repeating requests.
        var maximumPages = request.StyleTag != null && request.NpsRange.Maximum <= 2f
            ? 64 : request.StyleTag != null && request.NpsRange.Maximum <= 4f ? 24 : MaximumSamplePages;
        var fetchedPages = 0;
        var minimumNewPages = cachedPages.Count == 1 && cache.PageCount > 1 ? 1 : 0;
        while (fetchedPages < maximumPages && (candidates.Count < 5 || fetchedPages < minimumNewPages))
        {
            cancellationToken.ThrowIfCancellationRequested();
            int[] unvisited;
            lock (CacheLock) unvisited = Enumerable.Range(0, cache.PageCount)
                .Where(page => !cache.Pages.ContainsKey(page)).ToArray();
            if (unvisited.Length == 0) break;
            int page;
            lock (Random) page = unvisited[Random.Next(unvisited.Length)];
            var response = await FetchAsync(page, query, cancellationToken);
            lock (CacheLock) cache.Pages[page] = response;
            fetchedPages++;
            AddCandidates(response);
        }
        cancellationToken.ThrowIfCancellationRequested();
        Plugin.Log.Info($"[BeatSaver] Inspected {cache.Pages.Count} pages of {cache.PageCount} " +
                        $"({fetchedPages} newly sampled); " +
                        $"{candidates.Count} eligible maps, NPS={BeatSaverSearchRequest.NpsLabels[request.NpsSelection]}, " +
                        $"NJS={BeatSaverSearchRequest.NjsLabels[request.NjsSelection]}, " +
                        $"style={request.StyleTag ?? "ANY"}, duration={request.Duration}, " +
                        $"quality={BeatSaverSearchRequest.QualityLabels[request.QualitySelection]}.");
        return RecommendationEngine.SelectFromCandidates(candidates.Values);
    }

    internal static string BuildQuery(BeatSaverSearchRequest request)
    {
        var parameters = new List<string> { "order=Random", "pageSize=" + PageSize };
        void Add(string key, float? value)
        {
            if (value.HasValue)
                parameters.Add(key + "=" + value.Value.ToString("0.###", CultureInfo.InvariantCulture));
        }
        Add("minNps", request.NpsRange.Minimum);
        Add("maxNps", request.NpsRange.Maximum);
        Add("minDuration", request.Duration.GetMinimumSeconds());
        Add("maxDuration", request.Duration.GetMaximumSeconds());
        if (request.MinimumRating > 0) Add("minRating", request.MinimumRating);
        if (request.MinimumVotes > 0) parameters.Add("minVotes=" + request.MinimumVotes);
        if (request.StyleTag != null) parameters.Add("tags=" + Uri.EscapeDataString(request.StyleTag));
        if (request.StandardOnly) parameters.Add("characteristics=Standard");
        if (request.CuratedOnly) parameters.Add("curated=true");
        // Search has unusual automapper semantics: omitted = human maps,
        // false = AI only. Keep ranked and unranked maps in the same pool.
        return string.Join("&", parameters);
    }

    private static async Task<JObject> FetchAsync(int page, string query, CancellationToken token)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var response = await Client.GetAsync(Api + page + "?" + query, token);
            if (((int)response.StatusCode == 429 || (int)response.StatusCode == 503) && attempt < 2)
            {
                var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(attempt + 1);
                await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, Math.Min(5, wait.TotalSeconds))), token);
                continue;
            }
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync();
            token.ThrowIfCancellationRequested();
            var result = JObject.Parse(json);
            if (!(result["docs"] is JArray))
                throw new HttpRequestException("BeatSaver returned an invalid search response.");
            return result;
        }
    }

    internal static EvaluatedDifficulty? EvaluateMap(JObject document, BeatSaverSearchRequest request)
    {
        if (!MatchesMap(document, request, out var rating, out var duration)) return null;

        var version = LatestPublishedVersion(document);
        if (version?["diffs"] is not JArray diffs) return null;

        var map = CreateMap(document, version, duration);
        if (map?.Difficulties == null) return null;

        // Style detection needs the full spread, including charts outside the requested ranges.
        var charts = diffs.OfType<JObject>().ToList();
        EvaluatedDifficulty? best = null;
        foreach (var chart in charts)
        {
            var difficulty = MatchDifficulty(chart, charts, request);
            if (difficulty == null) continue;

            map.Difficulties.Add(difficulty);
            var score = ScoreDifficulty(difficulty, request, rating);
            if (best == null || score > best.Score)
                best = new EvaluatedDifficulty(map, difficulty, score);
        }

        return best;
    }

    private static bool MatchesMap(JObject document, BeatSaverSearchRequest request, out float rating, out int? duration)
    {
        rating = 0f;
        duration = null;
        if ((bool?)document["automapper"] == true || document["deletedAt"]?.Type == JTokenType.String)
            return false;

        var stats = document["stats"] as JObject;
        rating = (float?)stats?["score"] ?? 0f;
        if (!Finite(rating) || rating < request.MinimumRating) return false;

        var votes = ((int?)stats?["upvotes"] ?? 0) + ((int?)stats?["downvotes"] ?? 0);
        if (votes < request.MinimumVotes) return false;
        if (request.CuratedOnly && string.IsNullOrWhiteSpace((string?)document["curatedAt"])) return false;
        if (request.StyleTag != null && document["tags"]?.Values<string>().Contains(request.StyleTag) != true)
            return false;

        duration = (int?)(document["metadata"] as JObject)?["duration"];
        return request.Duration.Matches(duration);
    }

    private static JObject? LatestPublishedVersion(JObject document) =>
        document["versions"]?.OfType<JObject>()
            .Where(version => (string?)version["state"] == "Published")
            .OrderByDescending(version => (DateTimeOffset?)version["createdAt"] ?? DateTimeOffset.MinValue)
            .FirstOrDefault();

    private static RecommendationMap? CreateMap(JObject document, JObject version, int? duration)
    {
        var hash = (string?)version["hash"];
        var url = (string?)version["downloadURL"];
        if (string.IsNullOrWhiteSpace(hash) || string.IsNullOrWhiteSpace(url)) return null;

        var metadata = document["metadata"] as JObject;
        var cover = (string?)version["coverURL"];
        return new RecommendationMap
        {
            Id = (string?)document["id"],
            Hash = hash,
            Name = (string?)metadata?["songName"] ?? (string?)document["name"],
            SubName = (string?)metadata?["songSubName"],
            Author = (string?)metadata?["songAuthorName"],
            Mapper = (string?)metadata?["levelAuthorName"] ?? (string?)document["uploader"]?["name"],
            Duration = duration,
            DownloadUrl = url,
            CoverImage = cover,
            FullCoverImage = cover,
            Difficulties = new List<RecommendationDifficulty>()
        };
    }

    private static BeatSaverDifficulty? MatchDifficulty(
        JObject chart, IReadOnlyList<JObject> charts, BeatSaverSearchRequest request)
    {
        var mode = (string?)chart["characteristic"];
        if (mode == null || !PlayableModes.Contains(mode)) return null;
        if (request.StandardOnly && mode != "Standard") return null;

        var name = (string?)chart["difficulty"];
        if (name is not ("Easy" or "Normal" or "Hard" or "Expert" or "ExpertPlus")) return null;

        if ((float?)chart["nps"] is not float nps || nps <= 0 || !Matches(nps, request.NpsRange)) return null;
        if ((float?)chart["njs"] is not float njs || njs <= 0 || !Matches(njs, request.NjsRange)) return null;

        if (UnsupportedMods.Any(flag => (bool?)chart[flag] == true)) return null;

        var evidence = request.StyleTag == null
            ? "unrestricted"
            : BeatSaverDifficultyStyle.Match(chart, charts, request.StyleTag);
        if (evidence == null) return null;

        return new BeatSaverDifficulty(nps, njs, evidence)
        {
            DifficultyName = name,
            ModeName = mode
        };
    }

    private static float ScoreDifficulty(BeatSaverDifficulty difficulty, BeatSaverSearchRequest request, float rating) =>
        0.55f * Proximity(difficulty.Nps, request.NpsRange) +
        0.15f * Proximity(difficulty.Njs, request.NjsRange) +
        0.30f * Math.Max(0f, Math.Min(1f, rating));

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    private static bool Matches(float value, (float? Minimum, float? Maximum) range) =>
        Finite(value) && (!range.Minimum.HasValue || value >= range.Minimum.Value) &&
        (!range.Maximum.HasValue || value <= range.Maximum.Value);

    private static float Proximity(float value, (float? Minimum, float? Maximum) range)
    {
        if (!range.Minimum.HasValue || !range.Maximum.HasValue) return 1f;
        var halfWidth = (range.Maximum.Value - range.Minimum.Value) / 2f;
        return 0.3f + 0.7f * Math.Max(0f, 1f - Math.Abs(value - range.Minimum.Value - halfWidth) / halfWidth);
    }
}
