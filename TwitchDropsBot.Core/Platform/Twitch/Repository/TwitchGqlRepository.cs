using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FuzzySharp;
using GraphQL;
using GraphQL.Client.Http;
using GraphQL.Client.Serializer.SystemTextJson;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TwitchDropsBot.Core.Platform.Shared.Exceptions;
using TwitchDropsBot.Core.Platform.Shared.Repository;
using TwitchDropsBot.Core.Platform.Shared.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Bot;
using TwitchDropsBot.Core.Platform.Twitch.Device;
using TwitchDropsBot.Core.Platform.Twitch.Models;
using TwitchDropsBot.Core.Platform.Twitch.Models.Abstractions;
using TwitchDropsBot.Core.Platform.Twitch.Services;
using Constant = TwitchDropsBot.Core.Platform.Twitch.Utils.Constant;

namespace TwitchDropsBot.Core.Platform.Twitch.Repository;

public class TwitchGqlRepository : BotRepository<TwitchUser>
{
    private static readonly HttpClient MobileHttpClient = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        MaxConnectionsPerServer = 10,
    })
    {
        Timeout = TimeSpan.FromSeconds(20),
    };

    private TwitchDevice twitchDevice = Constant.TwitchDevice;
    private GraphQLHttpClient graphQLClient;
    private string clientSessionId;
    private readonly IOptionsMonitor<BotSettings> _botSettings;
    private JsonElement postmanCollection;
    private static readonly object _postmanLock = new object();
    private TwitchHttpService twitchHttpServiceGql;
    private readonly GqlRetryPolicy _retryPolicy = new();
    private ILogger _logger;

    private int LogLevel => _botSettings.CurrentValue.LogLevel;

    public TwitchGqlRepository(TwitchUser twitchUser, ILogger logger, IOptionsMonitor<BotSettings> botSettings)
    {
        BotUser = twitchUser;

        clientSessionId = GenerateClientSessionId("0123456789abcdef", 16);

        _botSettings = botSettings;
        twitchHttpServiceGql = new TwitchHttpService(twitchUser);

        _logger = logger;

        graphQLClient =
            new GraphQLHttpClient("https://gql.twitch.tv/gql", new SystemTextJsonSerializer(),
                twitchHttpServiceGql.HttpClient);
        // GraphQL.Client treats 4xx responses with a well-formed body as valid by default.
        // Require HTTP success so 401/403 and other 4xx flow through the typed retry/error policy.
        graphQLClient.Options.IsValidResponseToDeserialize = response => response.IsSuccessStatusCode;

        twitchHttpServiceGql.HttpClient.DefaultRequestHeaders.TryAddWithoutValidation("client-session-id", clientSessionId);
        if (!string.IsNullOrEmpty(BotUser.UniqueId))
        {
            twitchHttpServiceGql.HttpClient.DefaultRequestHeaders.TryAddWithoutValidation("x-device-id", BotUser.UniqueId);
        }

        lock (_postmanLock)
        {
            var jsonString =
                File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Postman/Twitch.postman_collection.json"));
            postmanCollection = JsonDocument.Parse(jsonString).RootElement;
        }
    }

    public async Task<List<AbstractCampaign>> FetchDropsAsync()
    {
        var query = CreateQuery("ViewerDropsDashboard");

        var response = await DoGQLRequestAsync(query);
        var data = response?.Data;

        if (data != null)
        {
            List<AbstractCampaign> campaigns = new List<AbstractCampaign>();
            List<DropCampaign> dropCampaigns = data.CurrentUser?.DropCampaigns ?? new List<DropCampaign>();
            List<RewardCampaign> rewardCampaigns = data.RewardCampaignsAvailableToUser ?? new List<RewardCampaign>();

            dropCampaigns = dropCampaigns
                .Where(dropCampaign => dropCampaign is { Status: "ACTIVE" })
                .ToList();
            rewardCampaigns.RemoveAll(campaign => campaign is null || campaign.Game is null);

            // Select only campaigns with a minute watched goal
            rewardCampaigns = rewardCampaigns.FindAll(rewardCampaign =>
                rewardCampaign.UnlockRequirements?.MinuteWatchedGoal is int minuteWatchedGoal && minuteWatchedGoal != 0);

            var noGames = dropCampaigns.FindAll(x => x.Game is null);
            _logger.LogInformation("{noGames.Count} campaign with no game bind to it", noGames.Count);
            foreach (var noGame in noGames)
            {
                _logger.LogInformation("Removing {name}", noGame.Name);
            }

            dropCampaigns.RemoveAll(x => x.Game is null);

            var favouriteGames = (BotUser.FavouriteGames ?? Enumerable.Empty<string>())
                .Where(game => !string.IsNullOrWhiteSpace(game))
                .ToList();
            var gameAliases = _botSettings.CurrentValue?.GameAliases;

            foreach (var dropCampaign in dropCampaigns)
            {
                MarkFavouriteGame(dropCampaign.Game, favouriteGames, gameAliases);
            }

            foreach (var rewardCampaign in rewardCampaigns)
            {
                MarkFavouriteGame(rewardCampaign.Game, favouriteGames, gameAliases);
            }

            campaigns.AddRange(dropCampaigns);

            rewardCampaigns = rewardCampaigns
                .OrderBy(x => x.UnlockRequirements?.MinuteWatchedGoal ?? int.MaxValue)
                .ToList();

            campaigns.AddRange(rewardCampaigns);

            return campaigns;
        }

        return new List<AbstractCampaign>();
    }

    private static void MarkFavouriteGame(Game? game, IReadOnlyList<string> favouriteGames,
        IReadOnlyDictionary<string, string>? aliases)
    {
        if (game is null || favouriteGames.Count == 0)
        {
            return;
        }

        if (GameNameMatcher.Matches(game, favouriteGames, aliases))
        {
            game.IsFavorite = true;
        }
    }

    public async Task<DropCampaign?> FetchTimeBasedDropsAsync(string dropId)
    {
        var query = CreateQuery("DropCampaignDetails");

        if (query.Variables is Dictionary<string, object?> variables)
        {
            variables["channelLogin"] = BotUser.Id;
            variables["dropID"] = dropId;
        }

        var response = await DoGQLRequestAsync(query);
        var dropCampaign = response?.Data?.User?.DropCampaign;

        if (dropCampaign != null)
        {
            if (dropCampaign.Id != dropId)
            {
                _logger.LogError("The drop ID does not match the drop campaign ID.");
            }

            dropCampaign.TimeBasedDrops ??= new List<TimeBasedDrop>();

            if (dropCampaign.TimeBasedDrops.Any(drop => drop is null || drop.RequiredSubs != 0))
            {
                _logger.LogInformation("{dropCampaign.Name} Removing time based drops that require subscription...",
                    dropCampaign.Name);
                dropCampaign.TimeBasedDrops.RemoveAll(drop => drop is null || drop.RequiredSubs != 0);
            }

            return dropCampaign;
        }

        return null;
    }

    public async Task<Inventory?> FetchInventoryDropsAsync()
    {
        var query = CreateQuery("Inventory");
        if (query.Variables is Dictionary<string, object?> variables)
        {
            variables["fetchRewardCampaigns"] = true;
        }

        var response = await DoGQLRequestAsync(query);

        Inventory? inventory = response?.Data?.CurrentUser?.Inventory;
        if (inventory is null)
        {
            return null;
        }

        inventory.DropCampaignsInProgress ??= new List<DropCampaign>();
        inventory.DropCampaignsInProgress.RemoveAll(dropCampaign => dropCampaign is null);

        foreach (var dropCampaign in inventory.DropCampaignsInProgress)
        {
            dropCampaign.TimeBasedDrops ??= new List<TimeBasedDrop>();
            dropCampaign.TimeBasedDrops = dropCampaign.TimeBasedDrops
                .Where(drop => drop is not null)
                .OrderBy(drop => drop.RequiredMinutesWatched)
                .ToList();

            if (dropCampaign.Game is not null && string.IsNullOrEmpty(dropCampaign.Game.DisplayName))
            {
                dropCampaign.Game.DisplayName = dropCampaign.Game.Name;
            }
        }

        return inventory;
    }

    public async Task<Notifications?> FetchNotificationsAsync(int? limit = 10)
    {
        var query = CreateQuery("OnsiteNotifications_ListNotifications");

        if (query.Variables is Dictionary<string, object?> variables)
        {
            variables["limit"] = limit;
        }

        var response = await DoGQLRequestAsync(query);

        return response?.Data?.CurrentUser?.Notifications;
    }

    public async Task<Game?> FetchDirectoryPageGameAsync(string slug, bool mustHaveDrops)
    {
        var query = CreateQuery("DirectoryPage_Game");

        if (query.Variables is Dictionary<string, object?> variables)
        {
            variables["slug"] = slug;

            // if must have drops, add {"DROPS_ENABLED"} to "systemFilters": []
            if (mustHaveDrops)
            {
                if (variables["options"] is Dictionary<string, object?> options)
                {
                    if (options.TryGetValue("systemFilters", out var systemFiltersObj) &&
                        systemFiltersObj is List<object> systemFilters)
                    {
                        options["systemFilters"] = new List<object> { "DROPS_ENABLED" };
                    }
                }
            }
        }

        var response = await DoGQLRequestAsync(query);

        return response?.Data?.Game;
    }

    public async Task<Game?> FetchGameByNameAsync(string name)
    {
        var query = new GraphQLRequest
        {
            OperationName = "GameByName",
            Query = @"query GameByName($name: String!) {
                game(name: $name) {
                    id
                    slug
                    displayName
                }
            }",
            Variables = new
            {
                name
            }
        };

        var response = await DoGQLRequestAsync(query);

        return response?.Data?.Game;
    }

    public async Task<string?> FetchCurrentUserProfileImageUrlAsync()
    {
        var query = new GraphQLRequest
        {
            OperationName = "CurrentUserProfile",
            Query = @"query CurrentUserProfile {
                currentUser {
                    profileImageURL(width: 150)
                }
            }"
        };

        var response = await DoGQLRequestAsync(query);
        return response?.Data?.CurrentUser?.ProfileImageURL;
    }

    public async Task<PlaybackAccessToken?> FetchPlaybackAccessTokenAsync(string login)
    {
        var query = CreateQuery("PlaybackAccessToken");

        if (query.Variables is Dictionary<string, object?> variables)
        {
            variables["login"] = login;
        }

        var response = await DoGQLRequestAsync(query);

        return response?.Data?.StreamPlaybackAccessToken;
    }

    public async Task<List<User>?> FetchStreamInformationAsync(string[] channels)
    {
        var queries = new List<GraphQLRequest>();

        foreach (var channel in channels)
        {
            var query = CreateQuery("VideoPlayerStreamInfoOverlayChannel");

            if (query.Variables is Dictionary<string, object?> variables)
            {
                variables["channel"] = channel;
            }

            queries.Add(query);
        }

        var resp = await DoGQLRequestAsync(queries);

        List<User> users = new List<User>();
        foreach (var item in resp.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !item.TryGetProperty("data", out var dataElement) ||
                dataElement.ValueKind != JsonValueKind.Object ||
                !dataElement.TryGetProperty("user", out var userElement) ||
                userElement.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };

            var user = JsonSerializer.Deserialize<User>(userElement.GetRawText(), options);
            if (user != null)
            {
                users.Add(user);
            }
        }

        return users;
    }

    public async Task<User?> FetchStreamInformationAsync(string channel)
    {
        var query = CreateQuery("VideoPlayerStreamInfoOverlayChannel");

        if (query.Variables is Dictionary<string, object?> variables)
        {
            variables["channel"] = channel;
        }

        var response = await DoGQLRequestAsync(query);

        return response?.Data?.User;
    }

    /// <summary>
    /// Fetch information about drops from a broadcaster's current session.
    /// usefull data available : CurrentMinutesWatched, requiredMinutesWatched
    /// </summary>
    /// <param name="channel">The broadcaster information to retrieve the session.</param>
    /// <returns>
    /// Return a <see cref="DropCurrentSession"/> from a broadcaster, or <c>null</c> if no data could be retrieved.
    /// </returns>
    public async Task<DropCurrentSession?> FetchCurrentSessionContextAsync(User channel)
    {
        var query = CreateQuery("DropCurrentSessionContext");

        if (query.Variables is Dictionary<string, object?> variables)
        {
            variables["channelLogin"] = channel.Login;
        }

        var response = await DoGQLRequestAsync(query);

        return response?.Data?.CurrentUser?.DropCurrentSession;
    }

    public async Task<List<DropsCampaign>> FetchDropCampaignsProgressAsync(User channel)
    {
        var query = CreateQuery("DropChannelCampaignsProgress");

        if (query.Variables is Dictionary<string, object?> variables)
        {
            variables["channelID"] = channel.Id;
        }

        var response = await DoGQLRequestAsync(query);

        List<DropsCampaign>? channelDropCampaignsProgress = response?.Data?.ChannelDropCampaignsProgress;

        if (channelDropCampaignsProgress is null)
        {
            return new List<DropsCampaign>();
        }

        channelDropCampaignsProgress.RemoveAll(x => x is null || IsSubscriptionOnlyCampaign(x));

        foreach (var dropsCampaign in channelDropCampaignsProgress)
        {
            if (dropsCampaign.RewardGroups is null)
            {
                continue;
            }

            foreach (var dropsCampaignRewardGroup in dropsCampaign.RewardGroups)
            {
                if (dropsCampaignRewardGroup?.Self is null)
                {
                    continue;
                }

                dropsCampaignRewardGroup.Self.CurrentMinutesWatched ??= 0;
                dropsCampaignRewardGroup.Self.CurrentSubs ??= 0;
            }
        }

        return channelDropCampaignsProgress;
    }

    private static bool IsSubscriptionOnlyCampaign(DropsCampaign campaign)
    {
        var rewardGroups = campaign.RewardGroups;
        if (rewardGroups is null || rewardGroups.Count == 0)
        {
            return true;
        }

        return rewardGroups.All(group => group?.ProgressCriteria?.RequirementType == "SUBS");
    }

    // The channel must be live to get the drops
    public async Task<List<DropCampaign>> FetchAvailableDropsAsync(string? channel)
    {
        if (channel == null)
        {
            return new List<DropCampaign>();
        }

        var query = CreateQuery("DropsHighlightService_AvailableDrops");

        if (query.Variables is Dictionary<string, object?> variables)
        {
            variables["channelID"] = channel;
        }

        var response = await DoGQLRequestAsync(query);

        var campaigns = response?.Data?.Channel?.ViewerDropCampaigns;
        if (campaigns != null)
        {
            campaigns.RemoveAll(campaign => campaign is null);

            foreach (var campaign in campaigns)
            {
                campaign.TimeBasedDrops ??= new List<TimeBasedDrop>();
                campaign.TimeBasedDrops.RemoveAll(drop => drop is null || drop.RequiredMinutesWatched == 0);
            }

            campaigns.RemoveAll(campaign => campaign.TimeBasedDrops.Count == 0);

            return campaigns;
        }

        return new List<DropCampaign>();
    }

    public async Task<dynamic?> SimulateWatchAsync(string compressedData)
    {
        var query = new GraphQLRequest
        {
            OperationName = "SendEvents",
            Query = @"
            mutation SendEvents($input: SendSpadeEventsInput!) {
                sendSpadeEvents(input: $input) {
                    statusCode
                }
            }
        ",
            Variables = new
            {
                input = new
                {
                    data = compressedData,
                    repository = "twilight",
                    encoding = "GZIP_B64",
                }
            }
        };

        var response = await DoGQLRequestAsync(query);

        return response;
    }

    public async Task<dynamic?> SimulateWatchMobileAsync(string compressedData)
    {
        var ct = BotUser.CancellationTokenSource?.Token ?? CancellationToken.None;
        using var content = new StringContent(compressedData, System.Text.Encoding.UTF8, "text/plain");

        using var response = await MobileHttpClient.PostAsync("https://trowel.twitch.tv/track", content, ct);
        response.EnsureSuccessStatusCode();

        return null;
    }

    public async Task<ClaimDropRewardsPayload?> ClaimDropAsync(string dropInstanceID)
    {
        var query = CreateQuery("DropsPage_ClaimDropRewards");

        query.Variables = new
        {
            input = new
            {
                dropInstanceID
            }
        };

        var resp = await DoGQLRequestAsync(query);

        return resp?.Data?.ClaimDropRewards;
    }

    public async Task<RewardCampaignCode> RewardCodeModal(string campaignId, string rewardId)
    {
        var query = CreateQuery("RewardCodeModal");
        if (query.Variables is Dictionary<string, object?> variables)
        {
            variables["rewardCampaignID"] = campaignId;
            variables["rewardID"] = rewardId;
        }

        var resp = await DoGQLRequestAsync(query);

        return ValidateRewardCode(resp?.Data?.CurrentUser?.Inventory?.RewardValue);
    }

    public static RewardCampaignCode ValidateRewardCode(RewardCampaignCode? rewardCampaignCode)
    {
        if (rewardCampaignCode is null)
        {
            throw new TwitchGraphQlException("RewardCodeModal",
                new[] { "Reward code was missing from the response." });
        }

        if (string.IsNullOrWhiteSpace(rewardCampaignCode.Value))
        {
            throw new TwitchGraphQlException("RewardCodeModal",
                new[] { "Reward code was empty in the response." });
        }

        return rewardCampaignCode;
    }

    public async Task<bool> HaveBadge(List<string> BadgeNames)
    {
        var query = CreateQuery("ChatSettings_Badges");

        if (query.Variables is Dictionary<string, object?> variables)
        {
            variables["channelLogin"] = BotUser.Login;
        }

        var resp = await DoGQLRequestAsync(query);

        var badges = resp?.Data?.CurrentUser?.AvailableBadges;
        if (badges is null || BadgeNames is null)
        {
            return false;
        }

        foreach (var badge in badges)
        {
            if (badge?.Title is null)
            {
                continue;
            }

            foreach (var badgeName in BadgeNames)
            {
                if (string.IsNullOrWhiteSpace(badgeName))
                {
                    continue;
                }

                var fuzzed = Fuzz.PartialRatio(badgeName.ToLower(), badge.Title.ToLower());
                // _logger.LogDebug($"{badgeName} - {badge.Title} = {fuzzed}");
                if (fuzzed >= 80)
                {
                    return true;
                }
            }
        }

        return false;
    }

    public async Task<bool> HaveEmote(List<string> emoteNames)
    {
        var query = CreateQuery("AvailableEmotesForChannelPaginated");

        if (query.Variables is Dictionary<string, object?> variables)
        {
            variables["channelID"] = BotUser.Id;
            variables["withOwner"] = false;
            variables["pageLimit"] = 350;
        }

        var resp = await DoGQLRequestAsync(query);

        var channel = resp?.Data?.Channel;
        var edges = channel?.Self?.AvailableEmoteSetsPaginated?.Edges;
        if (edges is null || emoteNames is null)
        {
            return false;
        }

        foreach (var edge in edges)
        {
            var emotes = edge?.Node?.emotes;
            if (emotes is null)
            {
                continue;
            }

            foreach (var emote in emotes.Where(x => x is { Type: EmoteType.LIMITED_TIME }))
            {
                if (emote?.Token is null)
                {
                    continue;
                }

                foreach (var emoteName in emoteNames)
                {
                    if (string.IsNullOrWhiteSpace(emoteName))
                    {
                        continue;
                    }

                    var fuzzed = Fuzz.PartialRatio(emoteName.ToLower(), emote.Token.ToLower());
                    // _logger.LogDebug($"{emoteName} - {emote.Token} = {fuzzed}");
                    if (fuzzed >= 80)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private async Task<GraphQLResponse<Data>?> DoGQLRequestAsync(GraphQLRequest query, string? name = null)
    {
        var ct = BotUser.CancellationTokenSource?.Token ?? CancellationToken.None;
        name ??= query.OperationName ?? "unknown";
        var maxAttempts = _retryPolicy.MaxAttempts;
        Exception? lastTransient = null;
        TimeSpan? lastRetryAfter = null;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            TimeSpan? retryAfter = null;
            Exception? transientException = null;

            try
            {
                var graphQLResponse = await graphQLClient.SendQueryAsync<Data>(query, ct);

                if (graphQLResponse.Errors is { Length: > 0 })
                {
                    var messages = graphQLResponse.Errors
                        .Select(error => string.IsNullOrWhiteSpace(error?.Message)
                            ? "Unknown GraphQL error"
                            : error!.Message)
                        .ToArray();
                    var persistedQueryNotFound = GqlRetryPolicy.IsPersistedQueryNotFound(messages);
                    _logger.LogError("Twitch GraphQL operation {Operation} failed: {Errors}",
                        name, string.Join("; ", messages));
                    throw new TwitchGraphQlException(name, messages, persistedQueryNotFound);
                }

                if (LogLevel > 0)
                {
                    _logger.LogDebug(
                        "Twitch GraphQL operation {Operation} succeeded (attempt {Attempt}/{MaxAttempts})",
                        name, attempt, maxAttempts);
                }

                return graphQLResponse;
            }
            catch (TwitchGraphQlException)
            {
                throw;
            }
            catch (GraphQLHttpRequestException ex)
            {
                var statusCode = ex.StatusCode;
                var kind = GqlRetryPolicy.Classify(statusCode);

                if (kind == GqlFailureKind.Auth)
                {
                    _logger.LogWarning(
                        "Twitch GraphQL operation {Operation} was rejected with HTTP {StatusCode}; authentication is required.",
                        name, (int)statusCode);
                    throw new TwitchAuthExpiredException(
                        $"Twitch rejected the request for '{name}' (HTTP {(int)statusCode}). Re-authenticate and press Reload.");
                }

                if (kind == GqlFailureKind.Fatal)
                {
                    _logger.LogError("Twitch GraphQL operation {Operation} failed with HTTP {StatusCode}.",
                        name, (int)statusCode);
                    throw new TwitchGraphQlException(name, new[] { $"HTTP {(int)statusCode}" });
                }

                retryAfter = GqlRetryPolicy.ParseRetryAfter(ex.ResponseHeaders?.RetryAfter, DateTimeOffset.UtcNow);
                transientException = ex;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                if (GqlRetryPolicy.Classify(ex) != GqlFailureKind.Transient)
                {
                    _logger.LogError(ex, "Twitch GraphQL operation {Operation} failed.", name);
                    throw;
                }

                transientException = ex;
            }

            lastTransient = transientException;
            lastRetryAfter = retryAfter;

            if (attempt >= maxAttempts)
            {
                break;
            }

            var delay = _retryPolicy.GetDelay(attempt, retryAfter);
            _logger.LogWarning(
                "Twitch GraphQL operation {Operation} failed transiently (attempt {Attempt}/{MaxAttempts}); retrying in {DelaySeconds:F1}s.",
                name, attempt, maxAttempts, delay.TotalSeconds);
            await Task.Delay(delay, ct);
        }

        throw new TwitchTransientException(
            $"Twitch GraphQL operation '{name}' failed after {maxAttempts} attempts.", lastRetryAfter, lastTransient);
    }

    private async Task<JsonElement> DoGQLRequestAsync(List<GraphQLRequest> queries, string? name = null)
    {
        var ct = BotUser.CancellationTokenSource?.Token ?? CancellationToken.None;
        name ??= queries.FirstOrDefault()?.OperationName ?? "unknown";
        var maxAttempts = _retryPolicy.MaxAttempts;

        var body = from q in queries
            select new
            {
                operationName = q.OperationName,
                variables = q.Variables,
                extensions = q.Extensions
            };

        var jsonContent = JsonSerializer.Serialize(body);
        Exception? lastTransient = null;
        TimeSpan? lastRetryAfter = null;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            TimeSpan? retryAfter = null;
            Exception? transientException = null;

            try
            {
                using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "https://gql.twitch.tv/gql")
                {
                    Content = new StringContent(jsonContent, System.Text.Encoding.UTF8, "application/json")
                };

                using var httpResponse = await graphQLClient.HttpClient.SendAsync(httpRequest, ct);

                if (!httpResponse.IsSuccessStatusCode)
                {
                    var statusCode = httpResponse.StatusCode;
                    var kind = GqlRetryPolicy.Classify(statusCode);

                    if (kind == GqlFailureKind.Auth)
                    {
                        _logger.LogWarning(
                            "Twitch GraphQL batch operation {Operation} was rejected with HTTP {StatusCode}; authentication is required.",
                            name, (int)statusCode);
                        throw new TwitchAuthExpiredException(
                            $"Twitch rejected the request for '{name}' (HTTP {(int)statusCode}). Re-authenticate and press Reload.");
                    }

                    if (kind == GqlFailureKind.Fatal)
                    {
                        _logger.LogError("Twitch GraphQL batch operation {Operation} failed with HTTP {StatusCode}.",
                            name, (int)statusCode);
                        throw new TwitchGraphQlException(name, new[] { $"HTTP {(int)statusCode}" });
                    }

                    retryAfter = GqlRetryPolicy.ParseRetryAfter(httpResponse.Headers.RetryAfter, DateTimeOffset.UtcNow);
                    transientException = new HttpRequestException(
                        $"Twitch GraphQL batch operation '{name}' failed with HTTP {(int)statusCode}.",
                        null, statusCode);
                }
                else
                {
                    var responseContent = await httpResponse.Content.ReadAsStringAsync(ct);
                    using var document = JsonDocument.Parse(responseContent);
                    var responseElement = document.RootElement.Clone();
                    ThrowIfBatchGraphQlErrors(responseElement, name);

                    if (LogLevel > 0)
                    {
                        _logger.LogDebug(
                            "Twitch GraphQL batch operation {Operation} succeeded (attempt {Attempt}/{MaxAttempts})",
                            name, attempt, maxAttempts);
                    }

                    return responseElement;
                }
            }
            catch (TwitchAuthExpiredException)
            {
                throw;
            }
            catch (TwitchGraphQlException)
            {
                throw;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                if (GqlRetryPolicy.Classify(ex) != GqlFailureKind.Transient)
                {
                    _logger.LogError(ex, "Twitch GraphQL batch operation {Operation} failed.", name);
                    throw;
                }

                retryAfter = null;
                transientException = ex;
            }

            lastTransient = transientException;
            lastRetryAfter = retryAfter;

            if (attempt >= maxAttempts)
            {
                break;
            }

            var delay = _retryPolicy.GetDelay(attempt, retryAfter);
            _logger.LogWarning(
                "Twitch GraphQL batch operation {Operation} failed transiently (attempt {Attempt}/{MaxAttempts}); retrying in {DelaySeconds:F1}s.",
                name, attempt, maxAttempts, delay.TotalSeconds);
            await Task.Delay(delay, ct);
        }

        throw new TwitchTransientException(
            $"Twitch GraphQL batch operation '{name}' failed after {maxAttempts} attempts.", lastRetryAfter,
            lastTransient);
    }

    private void ThrowIfBatchGraphQlErrors(JsonElement responseElement, string operationName)
    {
        var errors = new List<string>();

        void CollectErrors(JsonElement container)
        {
            if (container.ValueKind != JsonValueKind.Object ||
                !container.TryGetProperty("errors", out var errorsElement) ||
                errorsElement.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            foreach (var error in errorsElement.EnumerateArray())
            {
                if (error.ValueKind == JsonValueKind.Object &&
                    error.TryGetProperty("message", out var messageElement) &&
                    messageElement.ValueKind == JsonValueKind.String)
                {
                    errors.Add(messageElement.GetString() ?? "Unknown GraphQL error");
                }
                else if (error.ValueKind == JsonValueKind.String)
                {
                    errors.Add(error.GetString() ?? "Unknown GraphQL error");
                }
                else
                {
                    errors.Add("Unknown GraphQL error");
                }
            }
        }

        if (responseElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in responseElement.EnumerateArray())
            {
                CollectErrors(item);
            }
        }
        else
        {
            CollectErrors(responseElement);
        }

        if (errors.Count == 0)
        {
            return;
        }

        var persistedQueryNotFound = GqlRetryPolicy.IsPersistedQueryNotFound(errors);
        _logger.LogError("Twitch GraphQL batch operation {Operation} failed: {Errors}",
            operationName, string.Join("; ", errors));
        throw new TwitchGraphQlException(operationName, errors, persistedQueryNotFound);
    }

    private string GenerateClientSessionId(string chars, int length)
    {
        var random = new Random();
        return new string(Enumerable.Repeat(chars, length)
            .Select(s => s[random.Next(s.Length)]).ToArray());
    }

    public GraphQLRequest CreateQuery(string operationName)
    {
        var item = postmanCollection.GetProperty("item").EnumerateArray()
            .First(i => i.GetProperty("name").GetString() == $"{operationName}");

        var rawBody = item.GetProperty("request").GetProperty("body").GetProperty("raw");

        var jsonBody = JsonDocument.Parse(rawBody.GetString()).RootElement;

        // Check if the properties exist before accessing them
        Dictionary<string, object?>? variables = null;
        Dictionary<string, object?>? extensions = null;

        if (jsonBody.TryGetProperty("variables", out JsonElement variablesElement))
        {
            variables = DeserializeJsonElement(variablesElement);
        }

        if (jsonBody.TryGetProperty("extensions", out JsonElement extensionsElement))
        {
            extensions = DeserializeJsonElement(extensionsElement);
        }

        return new GraphQLRequest
        {
            OperationName = jsonBody.GetProperty("operationName").GetString(),
            Variables = variables,
            Extensions = extensions
        };
    }

    private Dictionary<string, object?> DeserializeJsonElement(JsonElement element)
    {
        var dictionary = new Dictionary<string, object?>();

        foreach (var property in element.EnumerateObject())
        {
            dictionary[property.Name] = ConvertJsonElement(property.Value);
        }

        return dictionary;
    }

    private object? ConvertJsonElement(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                return DeserializeJsonElement(element);
            case JsonValueKind.Array:
                var list = new List<object?>();
                foreach (var item in element.EnumerateArray())
                {
                    list.Add(ConvertJsonElement(item));
                }

                return list;
            case JsonValueKind.String:
                return element.GetString();
            case JsonValueKind.Number:
                if (element.TryGetInt32(out int intValue))
                {
                    return intValue;
                }

                if (element.TryGetInt64(out long longValue))
                {
                    return longValue;
                }

                if (element.TryGetDouble(out double doubleValue))
                {
                    return doubleValue;
                }

                break;
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            case JsonValueKind.Null:
                return null;
        }

        return element.GetRawText();
    }
}
