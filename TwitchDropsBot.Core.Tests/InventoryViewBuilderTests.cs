using TwitchDropsBot.Core.Platform.Twitch.Models;

namespace TwitchDropsBot.Core.Tests;

public class InventoryViewBuilderTests
{
    [Fact]
    public void Build_NullInventory_ReturnsEmptyList()
    {
        var items = InventoryViewBuilder.Build(null);

        Assert.Empty(items);
    }

    [Fact]
    public void Build_InProgressCampaignWithDrop_MapsAllDisplayFields()
    {
        var endAt = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        var game = new Game
        {
            DisplayName = "Game Display",
            Name = "Game Name",
            Slug = "game-slug",
            BoxArtUrl = "https://example.test/boxart.png"
        };
        var benefit = new DropBenefit
        {
            Name = "Benefit Reward",
            ImageAssetURL = "https://example.test/benefit.png",
            IsClaimed = false
        };
        var drop = new TimeBasedDrop
        {
            Id = "drop-1",
            Name = "Drop Name",
            RequiredMinutesWatched = 60,
            Self = new TimeBasedDropSelfEdge
            {
                CurrentMinutesWatched = 30,
                IsClaimed = false
            },
            BenefitEdges = new List<DropBenefitEdge>
            {
                new() { Benefit = benefit }
            }
        };
        var campaign = new DropCampaign
        {
            Id = "campaign-1",
            Name = "Campaign One",
            Game = game,
            EndAt = endAt,
            TimeBasedDrops = new List<TimeBasedDrop> { drop }
        };
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign> { campaign }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.Equal(InventoryViewSection.InProgress, item.Section);
        Assert.Equal("drop-1", item.Id);
        Assert.Equal("Benefit Reward", item.Name);
        Assert.Equal("Game Display", item.GameName);
        Assert.Equal("game-slug", item.GameSlug);
        Assert.Equal("Campaign One", item.CampaignName);
        Assert.Equal("campaign-1", item.CampaignId);
        Assert.Equal(30, item.CurrentMinutes);
        Assert.Equal(60, item.RequiredMinutes);
        Assert.False(item.IsClaimed);
        Assert.False(item.IsCampaignLevel);
        Assert.Equal("30/60 min", item.StatusText);
        Assert.Equal("https://example.test/benefit.png", item.ImageUrl);
        Assert.Equal("https://example.test/boxart.png", item.GameImageUrl);
        Assert.Equal(endAt, item.EndsAt);
    }

    [Fact]
    public void Build_EmptyBenefitEdges_FallsBackToDropNameAndDoesNotThrow()
    {
        var game = new Game { DisplayName = "Game", BoxArtUrl = "https://example.test/boxart.png" };
        var drop = new TimeBasedDrop
        {
            Id = "drop-2",
            Name = "Fallback Drop",
            RequiredMinutesWatched = 10,
            Self = null,
            BenefitEdges = new List<DropBenefitEdge>()
        };
        var campaign = new DropCampaign
        {
            Id = "campaign-2",
            Name = "Campaign",
            Game = game,
            TimeBasedDrops = new List<TimeBasedDrop> { drop }
        };
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign> { campaign }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.Equal("Fallback Drop", item.Name);
        Assert.False(item.IsClaimed);
        Assert.Equal(0, item.CurrentMinutes);
        Assert.Equal("0/10 min", item.StatusText);
        Assert.Equal("https://example.test/boxart.png", item.ImageUrl);
    }

    [Fact]
    public void Build_NullSelfWithMixedBenefitClaims_IsNotClaimed()
    {
        var drop = new TimeBasedDrop
        {
            Id = "drop-mixed-claims",
            Name = "Mixed Claims Drop",
            RequiredMinutesWatched = 10,
            Self = null,
            BenefitEdges = new List<DropBenefitEdge>
            {
                new() { Benefit = new DropBenefit { Name = "Claimed Benefit", IsClaimed = true } },
                new() { Benefit = new DropBenefit { Name = "Unclaimed Benefit", IsClaimed = false } }
            }
        };
        var campaign = new DropCampaign
        {
            Id = "campaign-mixed-claims",
            Name = "Campaign",
            Game = new Game { DisplayName = "Game" },
            TimeBasedDrops = new List<TimeBasedDrop> { drop }
        };
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign> { campaign }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.False(item.IsClaimed);
        Assert.Equal("0/10 min", item.StatusText);
    }

    [Fact]
    public void Build_NullSelfWithAllBenefitsClaimed_IsClaimed()
    {
        var drop = new TimeBasedDrop
        {
            Id = "drop-all-claimed",
            Name = "All Claimed Drop",
            RequiredMinutesWatched = 10,
            Self = null,
            BenefitEdges = new List<DropBenefitEdge>
            {
                new() { Benefit = new DropBenefit { Name = "First Benefit", IsClaimed = true } },
                new() { Benefit = null },
                new() { Benefit = new DropBenefit { Name = "Second Benefit", IsClaimed = true } }
            }
        };
        var campaign = new DropCampaign
        {
            Id = "campaign-all-claimed",
            Name = "Campaign",
            Game = new Game { DisplayName = "Game" },
            TimeBasedDrops = new List<TimeBasedDrop> { drop }
        };
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign> { campaign }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.True(item.IsClaimed);
        Assert.Equal("Claimed", item.StatusText);
    }

    [Fact]
    public void Build_NullBenefitEdges_DoesNotThrowAndUsesDropFallback()
    {
        var drop = new TimeBasedDrop
        {
            Id = "drop-null-benefits",
            Name = "Null Benefits Drop",
            RequiredMinutesWatched = 10,
            Self = null,
            BenefitEdges = null!
        };
        var campaign = new DropCampaign
        {
            Id = "campaign-null-benefits",
            Name = "Campaign",
            Game = new Game { DisplayName = "Game" },
            TimeBasedDrops = new List<TimeBasedDrop> { drop }
        };
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign> { campaign }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.Equal("Null Benefits Drop", item.Name);
        Assert.False(item.IsClaimed);
        Assert.Equal("0/10 min", item.StatusText);
    }

    [Fact]
    public void Build_CampaignWithoutTimeBasedDrops_EmitsCampaignLevelItem()
    {
        var campaign = new DropCampaign
        {
            Id = "campaign-empty",
            Name = "Empty Campaign",
            Game = new Game { DisplayName = "Game" },
            TimeBasedDrops = new List<TimeBasedDrop>()
        };
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign> { campaign }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.True(item.IsCampaignLevel);
        Assert.Equal(InventoryViewSection.InProgress, item.Section);
        Assert.Equal("Empty Campaign", item.Name);
        Assert.Equal("campaign-empty", item.Id);
        Assert.Equal("Campaign in progress", item.StatusText);
        Assert.Equal(0, item.RequiredMinutes);
    }

    [Fact]
    public void Build_TimeBasedDropsContainsOnlyNullElements_EmitsCampaignLevelItem()
    {
        var campaign = new DropCampaign
        {
            Id = "campaign-null-drops",
            Name = "Null Drops Campaign",
            Game = new Game { DisplayName = "Game" },
            TimeBasedDrops = new List<TimeBasedDrop> { null!, null! }
        };
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign> { campaign }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.True(item.IsCampaignLevel);
        Assert.Equal("Null Drops Campaign", item.Name);
        Assert.Equal("Campaign in progress", item.StatusText);
    }

    [Fact]
    public void Build_NullTimeBasedDrops_EmitsCampaignLevelItem()
    {
        var campaign = new DropCampaign
        {
            Id = "campaign-null-drop-list",
            Name = "Null Drop List Campaign",
            Game = new Game { DisplayName = "Game" },
            TimeBasedDrops = null!
        };
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign> { campaign }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.True(item.IsCampaignLevel);
        Assert.Equal("Null Drop List Campaign", item.Name);
        Assert.Equal("Campaign in progress", item.StatusText);
    }

    [Fact]
    public void Build_NullEarnedDropRewards_DoesNotThrow()
    {
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign>(),
            EarnedDropRewards = null
        };

        var items = InventoryViewBuilder.Build(inventory);

        Assert.Empty(items);
    }

    [Fact]
    public void Build_NullDropCampaignsInProgress_DoesNotThrowAndReturnsEmpty()
    {
        var inventory = new Inventory
        {
            DropCampaignsInProgress = null!
        };

        var items = InventoryViewBuilder.Build(inventory);

        Assert.Empty(items);
    }

    [Fact]
    public void Build_NullEarnedDropRewardsEdges_DoesNotThrowAndReturnsEmpty()
    {
        var inventory = new Inventory
        {
            EarnedDropRewards = new EarnedDropRewardConnection { Edges = null! }
        };

        var items = InventoryViewBuilder.Build(inventory);

        Assert.Empty(items);
    }

    [Fact]
    public void Build_NullGameEventDropsEdges_DoesNotThrowAndReturnsEmpty()
    {
        var inventory = new Inventory
        {
            GameEventDropsConnection = new UserDropRewardConnection { Edges = null! }
        };

        var items = InventoryViewBuilder.Build(inventory);

        Assert.Empty(items);
    }

    [Fact]
    public void Build_NullCollectionsAndNullElements_DoesNotThrow()
    {
        var campaignWithNullDrops = new DropCampaign
        {
            Id = "campaign-null",
            Name = "Null Drops",
            TimeBasedDrops = null!
        };
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign> { null!, campaignWithNullDrops },
            GameEventDropsConnection = null!,
            EarnedDropRewards = new EarnedDropRewardConnection { Edges = null! }
        };

        var items = InventoryViewBuilder.Build(inventory);

        var item = Assert.Single(items);
        Assert.True(item.IsCampaignLevel);
        Assert.Equal("Null Drops", item.Name);
    }

    [Fact]
    public void Build_NullElementsInsideCollections_AreSkipped()
    {
        var validDrop = new TimeBasedDrop
        {
            Id = "drop-valid",
            Name = "Valid Drop",
            RequiredMinutesWatched = 10,
            BenefitEdges = new List<DropBenefitEdge>
            {
                null!,
                new() { Benefit = new DropBenefit { Name = "Valid Benefit" } }
            }
        };
        var campaign = new DropCampaign
        {
            Id = "campaign-valid",
            Name = "Valid Campaign",
            Game = new Game { DisplayName = "Game" },
            TimeBasedDrops = new List<TimeBasedDrop> { null!, validDrop }
        };
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign> { null!, campaign },
            EarnedDropRewards = new EarnedDropRewardConnection
            {
                Edges = new List<EarnedDropRewardEdge> { null!, new() { Node = null! } }
            },
            GameEventDropsConnection = new UserDropRewardConnection
            {
                Edges = new List<UserDropRewardEdge> { null!, new() { Node = null! } }
            }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.Equal("Valid Benefit", item.Name);
        Assert.Equal("Valid Campaign", item.CampaignName);
        Assert.Equal("Game", item.GameName);
    }

    [Fact]
    public void Build_EarnedRewardEdge_MapsEarnedSectionNameAndClaimedStatus()
    {
        var endAt = new DateTime(2026, 11, 30, 10, 0, 0, DateTimeKind.Utc);
        var inventory = new Inventory
        {
            EarnedDropRewards = new EarnedDropRewardConnection
            {
                Edges = new List<EarnedDropRewardEdge>
                {
                    new()
                    {
                        Node = new EarnedDropReward
                        {
                            Id = "earned-1",
                            Status = "claimed",
                            Item = new DropsReward
                            {
                                Id = "item-1",
                                Name = "Earned Reward",
                                ThumbnailURL = "https://example.test/earned.png"
                            },
                            Campaign = new DropsCampaign
                            {
                                Id = "earned-campaign",
                                Name = "Earned Campaign",
                                EndAt = endAt,
                                Game = new Game
                                {
                                    DisplayName = "Earned Game",
                                    Slug = "earned-game",
                                    BoxArtUrl = "https://example.test/earned-boxart.png"
                                }
                            }
                        }
                    }
                }
            }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.Equal(InventoryViewSection.Earned, item.Section);
        Assert.Equal("earned-1", item.Id);
        Assert.Equal("Earned Reward", item.Name);
        Assert.Equal("Earned Game", item.GameName);
        Assert.Equal("earned-game", item.GameSlug);
        Assert.Equal("Earned Campaign", item.CampaignName);
        Assert.Equal("earned-campaign", item.CampaignId);
        Assert.True(item.IsClaimed);
        Assert.Equal("Claimed", item.StatusText);
        Assert.Equal("https://example.test/earned.png", item.ImageUrl);
        Assert.Equal("https://example.test/earned-boxart.png", item.GameImageUrl);
        Assert.Equal(endAt, item.EndsAt);
        Assert.False(item.IsCampaignLevel);
    }

    [Fact]
    public void Build_EarnedCampaignWithoutName_UsesBrandNameAsCampaignName()
    {
        var inventory = new Inventory
        {
            EarnedDropRewards = new EarnedDropRewardConnection
            {
                Edges = new List<EarnedDropRewardEdge>
                {
                    new()
                    {
                        Node = new EarnedDropReward
                        {
                            Id = "earned-brand",
                            Status = "CLAIMED",
                            Item = new DropsReward { Name = "Brand Reward" },
                            Campaign = new DropsCampaign
                            {
                                Id = "brand-campaign",
                                Name = null!,
                                BrandName = "FragPunk"
                            }
                        }
                    }
                }
            }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.Equal("FragPunk", item.CampaignName);
    }

    [Fact]
    public void Build_EarnedCampaignWithoutNameBrandOrGame_FallsBackToEarnedAndOtherRewards()
    {
        var inventory = new Inventory
        {
            EarnedDropRewards = new EarnedDropRewardConnection
            {
                Edges = new List<EarnedDropRewardEdge>
                {
                    new()
                    {
                        Node = new EarnedDropReward
                        {
                            Id = "earned-unknown",
                            Status = "CLAIMED",
                            Item = new DropsReward { Name = "Unknown Reward" },
                            Campaign = new DropsCampaign
                            {
                                Id = "unknown-campaign",
                                Name = null!,
                                BrandName = null!,
                                Game = null!
                            }
                        }
                    }
                }
            }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.Equal("Other rewards", item.CampaignName);
        Assert.Equal("Earned rewards", item.GameName);
    }

    [Fact]
    public void Build_EarnedCampaignWithoutDetails_UsesCampaignNameLookup()
    {
        var inventory = new Inventory
        {
            EarnedDropRewards = new EarnedDropRewardConnection
            {
                Edges = new List<EarnedDropRewardEdge>
                {
                    new()
                    {
                        Node = new EarnedDropReward
                        {
                            Id = "earned-lookup",
                            Status = "CLAIMED",
                            Item = new DropsReward { Name = "Lookup Reward" },
                            Campaign = new DropsCampaign
                            {
                                Id = "lookup-campaign",
                                Name = null!,
                                BrandName = null!,
                                Game = null!
                            }
                        }
                    }
                }
            }
        };
        var campaignNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["LOOKUP-CAMPAIGN"] = "2026 Grand Finals I"
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory, campaignNames));

        Assert.Equal("2026 Grand Finals I", item.CampaignName);
        Assert.Equal("Earned rewards", item.GameName);
        Assert.Equal("lookup-campaign", item.CampaignId);
    }

    [Fact]
    public void Build_EarnedCampaignWithoutLookupMatch_FallsBackToOtherRewards()
    {
        var inventory = new Inventory
        {
            EarnedDropRewards = new EarnedDropRewardConnection
            {
                Edges = new List<EarnedDropRewardEdge>
                {
                    new()
                    {
                        Node = new EarnedDropReward
                        {
                            Id = "earned-no-match",
                            Status = "CLAIMED",
                            Item = new DropsReward { Name = "No Match Reward" },
                            Campaign = new DropsCampaign
                            {
                                Id = "no-match-campaign",
                                Name = null!,
                                BrandName = null!,
                                Game = null!
                            }
                        }
                    }
                }
            }
        };
        var campaignNames = new Dictionary<string, string>
        {
            ["some-other-campaign"] = "Some Other Campaign"
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory, campaignNames));

        Assert.Equal("Other rewards", item.CampaignName);
        Assert.Equal("Earned rewards", item.GameName);
    }

    [Fact]
    public void Build_EarnedCampaignWithDetailsURLOnly_UsesDetailsHostAsGameName()
    {
        var inventory = new Inventory
        {
            EarnedDropRewards = new EarnedDropRewardConnection
            {
                Edges = new List<EarnedDropRewardEdge>
                {
                    new()
                    {
                        Node = new EarnedDropReward
                        {
                            Id = "earned-host",
                            Status = "CLAIMED",
                            Item = new DropsReward { Name = "Host Reward" },
                            Campaign = new DropsCampaign
                            {
                                Id = "host-campaign",
                                Name = null!,
                                BrandName = null!,
                                DetailsURL = "https://www.marvelrivals.com/twitchdrops/",
                                Game = null!
                            }
                        }
                    }
                }
            }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.Equal("marvelrivals.com", item.GameName);
        Assert.Equal("Other rewards", item.CampaignName);
    }

    [Fact]
    public void Build_EarnedCampaignWithInvalidDetailsURL_FallsBackToEarnedRewards()
    {
        var inventory = new Inventory
        {
            EarnedDropRewards = new EarnedDropRewardConnection
            {
                Edges = new List<EarnedDropRewardEdge>
                {
                    new()
                    {
                        Node = new EarnedDropReward
                        {
                            Id = "earned-relative-host",
                            Status = "CLAIMED",
                            Item = new DropsReward { Name = "Relative Host Reward" },
                            Campaign = new DropsCampaign
                            {
                                Id = "relative-host-campaign",
                                Name = null!,
                                BrandName = null!,
                                DetailsURL = "/twitchdrops/",
                                Game = null!
                            }
                        }
                    }
                }
            }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.Equal("Earned rewards", item.GameName);
        Assert.Equal("Other rewards", item.CampaignName);
    }

    [Fact]
    public void Build_EarnedCampaignWithoutGame_UsesBrandNameAsGameName()
    {
        var inventory = new Inventory
        {
            EarnedDropRewards = new EarnedDropRewardConnection
            {
                Edges = new List<EarnedDropRewardEdge>
                {
                    new()
                    {
                        Node = new EarnedDropReward
                        {
                            Id = "earned-brand-game",
                            Status = "CLAIMED",
                            Item = new DropsReward { Name = "Brand Game Reward" },
                            Campaign = new DropsCampaign
                            {
                                Id = "brand-game-campaign",
                                Name = "Brand Game Campaign",
                                BrandName = "FragPunk",
                                Game = null!
                            }
                        }
                    }
                }
            }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.Equal("FragPunk", item.GameName);
    }

    [Fact]
    public void Build_EarnedRewardEdgeNotClaimed_StatusIsReadyToClaim()
    {
        var inventory = new Inventory
        {
            EarnedDropRewards = new EarnedDropRewardConnection
            {
                Edges = new List<EarnedDropRewardEdge>
                {
                    new()
                    {
                        Node = new EarnedDropReward
                        {
                            Id = "earned-ready",
                            Status = "IN_PROGRESS",
                            Item = new DropsReward { Name = "Ready Reward" },
                            Campaign = new DropsCampaign { Name = "Campaign", Game = new Game() }
                        }
                    }
                }
            }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.False(item.IsClaimed);
        Assert.Equal("Ready to claim", item.StatusText);
    }

    [Fact]
    public void Build_ProgressMeetsRequirement_StatusIsReadyToClaim()
    {
        var drop = new TimeBasedDrop
        {
            Id = "drop-complete",
            Name = "Completed Progress Drop",
            RequiredMinutesWatched = 60,
            Self = new TimeBasedDropSelfEdge
            {
                CurrentMinutesWatched = 75,
                IsClaimed = false
            },
            BenefitEdges = new List<DropBenefitEdge>
            {
                new() { Benefit = new DropBenefit { Name = "Reward" } }
            }
        };
        var campaign = new DropCampaign
        {
            Id = "campaign-complete",
            Name = "Campaign",
            Game = new Game { DisplayName = "Game" },
            TimeBasedDrops = new List<TimeBasedDrop> { drop }
        };
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign> { campaign }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.False(item.IsClaimed);
        Assert.Equal(75, item.CurrentMinutes);
        Assert.Equal(60, item.RequiredMinutes);
        Assert.Equal("Ready to claim", item.StatusText);
    }

    [Fact]
    public void Build_GameEventDrop_MapsGameEventsSectionConnectedStatusAndCountSuffix()
    {
        var awardedAt = new DateTime(2026, 11, 20, 8, 30, 0, DateTimeKind.Utc);
        var inventory = new Inventory
        {
            GameEventDropsConnection = new UserDropRewardConnection
            {
                Edges = new List<UserDropRewardEdge>
                {
                    new()
                    {
                        Node = new UserDropReward
                        {
                            Id = "game-event-1",
                            Name = "Event Drop",
                            ImageURL = "https://example.test/event.png",
                            IsConnected = true,
                            TotalCount = 3,
                            LastAwardedAt = awardedAt
                        }
                    }
                }
            }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.Equal(InventoryViewSection.GameEvents, item.Section);
        Assert.Equal("game-event-1", item.Id);
        Assert.Equal("Event Drop", item.Name);
        Assert.Equal("Game events", item.GameName);
        Assert.Equal("Game event drops", item.CampaignName);
        Assert.Equal("Connected x3", item.StatusText);
        Assert.Equal("https://example.test/event.png", item.ImageUrl);
        Assert.Equal(awardedAt, item.LastAwardedAt);
    }

    [Fact]
    public void Build_GameEventDropDisconnectedWithoutCount_SaysNotConnected()
    {
        var inventory = new Inventory
        {
            GameEventDropsConnection = new UserDropRewardConnection
            {
                Edges = new List<UserDropRewardEdge>
                {
                    new()
                    {
                        Node = new UserDropReward
                        {
                            Id = "game-event-2",
                            Name = "Event Drop",
                            IsConnected = false,
                            TotalCount = 1
                        }
                    }
                }
            }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.Equal("Not connected", item.StatusText);
    }

    [Fact]
    public void Build_GameEventDropDefaultLastAwardedAt_MapsToNull()
    {
        var inventory = new Inventory
        {
            GameEventDropsConnection = new UserDropRewardConnection
            {
                Edges = new List<UserDropRewardEdge>
                {
                    new()
                    {
                        Node = new UserDropReward
                        {
                            Id = "game-event-default-date",
                            Name = "Never Awarded",
                            IsConnected = true,
                            TotalCount = 1,
                            LastAwardedAt = default
                        }
                    }
                }
            }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.Null(item.LastAwardedAt);
    }

    [Fact]
    public void Build_NullGame_FallsBackToUnknownGame()
    {
        var campaign = new DropCampaign
        {
            Id = "campaign-nogame",
            Name = "No Game Campaign",
            Game = null,
            TimeBasedDrops = new List<TimeBasedDrop>
            {
                new()
                {
                    Id = "drop-nogame",
                    Name = "Drop",
                    RequiredMinutesWatched = 5,
                    BenefitEdges = new List<DropBenefitEdge>()
                }
            }
        };
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign> { campaign }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.Equal("Unknown game", item.GameName);
        Assert.Null(item.GameSlug);
        Assert.Null(item.GameImageUrl);
    }

    [Fact]
    public void Build_GameWithoutDisplayName_UsesGameName()
    {
        var campaign = new DropCampaign
        {
            Id = "campaign-noname",
            Name = "Campaign",
            Game = new Game { DisplayName = null, Name = "Fallback Game Name" },
            TimeBasedDrops = new List<TimeBasedDrop>
            {
                new()
                {
                    Id = "drop-noname",
                    Name = "Drop",
                    RequiredMinutesWatched = 5,
                    BenefitEdges = new List<DropBenefitEdge>()
                }
            }
        };
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign> { campaign }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.Equal("Fallback Game Name", item.GameName);
    }

    [Fact]
    public void Build_DuplicateEarnedAndGameEventId_KeepsFirstItemOnly()
    {
        var inventory = new Inventory
        {
            EarnedDropRewards = new EarnedDropRewardConnection
            {
                Edges = new List<EarnedDropRewardEdge>
                {
                    new()
                    {
                        Node = new EarnedDropReward
                        {
                            Id = "duplicate-id",
                            Status = "CLAIMED",
                            Item = new DropsReward { Name = "Earned First" },
                            Campaign = new DropsCampaign { Name = "Campaign", Game = new Game() }
                        }
                    }
                }
            },
            GameEventDropsConnection = new UserDropRewardConnection
            {
                Edges = new List<UserDropRewardEdge>
                {
                    new()
                    {
                        Node = new UserDropReward
                        {
                            Id = "duplicate-id",
                            Name = "Game Event Second",
                            IsConnected = true,
                            TotalCount = 1
                        }
                    }
                }
            }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.Equal("duplicate-id", item.Id);
        Assert.Equal("Earned First", item.Name);
        Assert.Equal(InventoryViewSection.Earned, item.Section);
    }

    [Fact]
    public void Build_SortsInProgressBeforeEarnedAndOrdersByGameCampaignRequiredMinutesName()
    {
        static DropCampaign Campaign(string id, string name, string gameName, params TimeBasedDrop[] drops) => new()
        {
            Id = id,
            Name = name,
            Game = new Game { DisplayName = gameName },
            TimeBasedDrops = drops.ToList()
        };

        static TimeBasedDrop Drop(string id, string name, int required) => new()
        {
            Id = id,
            Name = name,
            RequiredMinutesWatched = required,
            BenefitEdges = new List<DropBenefitEdge>()
        };

        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign>
            {
                Campaign("c-zeta", "Zeta Campaign", "Zeta Game", Drop("d-zeta", "Zeta Drop", 10)),
                Campaign("c-alpha-2", "Beta Campaign", "Alpha Game", Drop("d-alpha-2", "Beta Drop", 10)),
                Campaign("c-alpha-1", "Alpha Campaign", "Alpha Game",
                    Drop("d-required-60", "Drop 60", 60),
                    Drop("d-required-30", "Drop 30", 30)),
                Campaign("c-earned-game", "Earned Campaign", "AAA Game",
                    Drop("d-earned-game", "AAA Drop", 10))
            },
            EarnedDropRewards = new EarnedDropRewardConnection
            {
                Edges = new List<EarnedDropRewardEdge>
                {
                    new()
                    {
                        Node = new EarnedDropReward
                        {
                            Id = "earned-z",
                            Status = "CLAIMED",
                            Item = new DropsReward { Name = "Earned Z" },
                            Campaign = new DropsCampaign { Name = "Z Campaign", Game = new Game { DisplayName = "Z Game" } }
                        }
                    },
                    new()
                    {
                        Node = new EarnedDropReward
                        {
                            Id = "earned-a",
                            Status = "CLAIMED",
                            Item = new DropsReward { Name = "Earned A" },
                            Campaign = new DropsCampaign { Name = "A Campaign", Game = new Game { DisplayName = "A Game" } }
                        }
                    }
                }
            }
        };

        var items = InventoryViewBuilder.Build(inventory);

        Assert.Equal(7, items.Count);
        Assert.All(items.Take(5), item => Assert.Equal(InventoryViewSection.InProgress, item.Section));
        Assert.Equal("d-earned-game", items[0].Id); // AAA Game sorts before Alpha Game
        Assert.Equal("d-required-30", items[1].Id); // Alpha Game / Alpha Campaign / 30 min
        Assert.Equal("d-required-60", items[2].Id);
        Assert.Equal("d-alpha-2", items[3].Id); // Alpha Game / Beta Campaign
        Assert.Equal("d-zeta", items[4].Id); // Zeta Game
        Assert.Equal(InventoryViewSection.Earned, items[5].Section);
        Assert.Equal("earned-a", items[5].Id);
        Assert.Equal("earned-z", items[6].Id);
    }

    [Fact]
    public void Build_InProgressDrop_AccountLinkRequiredAndNotConnected_PopulatesLinkMetadata()
    {
        var campaign = new DropCampaign
        {
            Id = "campaign-link",
            Name = "Link Campaign",
            Game = new Game { DisplayName = "Game" },
            AccountLinkURL = "https://www.twitch.tv/settings/connections",
            DetailsURL = "https://example.test/details",
            Self = new DropCampaignSelfEdge { IsAccountConnected = false },
            TimeBasedDrops = new List<TimeBasedDrop>
            {
                new()
                {
                    Id = "drop-link",
                    Name = "Drop",
                    RequiredMinutesWatched = 10,
                    BenefitEdges = new List<DropBenefitEdge>()
                }
            }
        };
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign> { campaign }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.False(item.IsAccountConnected);
        Assert.True(item.NeedsAccountLink);
        Assert.Equal("https://www.twitch.tv/settings/connections", item.AccountLinkURL);
        Assert.Equal("https://example.test/details", item.DetailsURL);
    }

    [Fact]
    public void Build_InProgressDrop_AccountLinkRequiredAndConnected_DoesNotNeedLink()
    {
        var campaign = new DropCampaign
        {
            Id = "campaign-linked",
            Name = "Linked Campaign",
            Game = new Game { DisplayName = "Game" },
            AccountLinkURL = "https://www.twitch.tv/settings/connections",
            DetailsURL = "https://example.test/details",
            Self = new DropCampaignSelfEdge { IsAccountConnected = true },
            TimeBasedDrops = new List<TimeBasedDrop>
            {
                new()
                {
                    Id = "drop-linked",
                    Name = "Drop",
                    RequiredMinutesWatched = 10,
                    BenefitEdges = new List<DropBenefitEdge>()
                }
            }
        };
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign> { campaign }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.True(item.IsAccountConnected);
        Assert.False(item.NeedsAccountLink);
        Assert.Equal("https://www.twitch.tv/settings/connections", item.AccountLinkURL);
        Assert.Equal("https://example.test/details", item.DetailsURL);
    }

    [Fact]
    public void Build_InProgressDrop_AccountLinkRequiredWithoutSelf_NeedsLinkAndConnectionIsNull()
    {
        var campaign = new DropCampaign
        {
            Id = "campaign-no-self",
            Name = "No Self Campaign",
            Game = new Game { DisplayName = "Game" },
            AccountLinkURL = "https://example.test/link",
            Self = null,
            TimeBasedDrops = new List<TimeBasedDrop>
            {
                new()
                {
                    Id = "drop-no-self",
                    Name = "Drop",
                    RequiredMinutesWatched = 10,
                    BenefitEdges = new List<DropBenefitEdge>()
                }
            }
        };
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign> { campaign }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.Null(item.IsAccountConnected);
        Assert.True(item.NeedsAccountLink);
        Assert.Equal("https://example.test/link", item.AccountLinkURL);
    }

    [Fact]
    public void Build_InProgressDrop_NoAccountLinkRequired_DoesNotNeedLink()
    {
        var campaign = new DropCampaign
        {
            Id = "campaign-no-link",
            Name = "No Link Campaign",
            Game = new Game { DisplayName = "Game" },
            AccountLinkURL = "https://twitch.tv/",
            Self = new DropCampaignSelfEdge { IsAccountConnected = false },
            TimeBasedDrops = new List<TimeBasedDrop>
            {
                new()
                {
                    Id = "drop-no-link",
                    Name = "Drop",
                    RequiredMinutesWatched = 10,
                    BenefitEdges = new List<DropBenefitEdge>()
                }
            }
        };
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign> { campaign }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.False(item.IsAccountConnected);
        Assert.False(item.NeedsAccountLink);
    }

    [Fact]
    public void Build_CampaignLevelInProgressItem_PopulatesLinkMetadata()
    {
        var campaign = new DropCampaign
        {
            Id = "campaign-level-link",
            Name = "Campaign Level Link",
            Game = new Game { DisplayName = "Game" },
            AccountLinkURL = "https://www.twitch.tv/settings/connections",
            DetailsURL = "https://example.test/campaign",
            Self = new DropCampaignSelfEdge { IsAccountConnected = false },
            TimeBasedDrops = new List<TimeBasedDrop>()
        };
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign> { campaign }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.True(item.IsCampaignLevel);
        Assert.False(item.IsAccountConnected);
        Assert.True(item.NeedsAccountLink);
        Assert.Equal("https://www.twitch.tv/settings/connections", item.AccountLinkURL);
        Assert.Equal("https://example.test/campaign", item.DetailsURL);
    }

    [Fact]
    public void Build_EarnedAndGameEventItems_KeepDefaultLinkMetadata()
    {
        var inventory = new Inventory
        {
            EarnedDropRewards = new EarnedDropRewardConnection
            {
                Edges = new List<EarnedDropRewardEdge>
                {
                    new()
                    {
                        Node = new EarnedDropReward
                        {
                            Id = "earned-meta",
                            Status = "CLAIMED",
                            Item = new DropsReward { Name = "Earned Reward" },
                            Campaign = new DropsCampaign
                            {
                                Id = "earned-meta-campaign",
                                Name = "Campaign",
                                Game = new Game { DisplayName = "Game" }
                            }
                        }
                    }
                }
            },
            GameEventDropsConnection = new UserDropRewardConnection
            {
                Edges = new List<UserDropRewardEdge>
                {
                    new()
                    {
                        Node = new UserDropReward
                        {
                            Id = "event-meta",
                            Name = "Event Drop",
                            IsConnected = true,
                            TotalCount = 1
                        }
                    }
                }
            }
        };

        var items = InventoryViewBuilder.Build(inventory);

        Assert.Equal(2, items.Count);
        Assert.All(items, item =>
        {
            Assert.Null(item.IsAccountConnected);
            Assert.False(item.NeedsAccountLink);
            Assert.Null(item.AccountLinkURL);
            Assert.Null(item.DetailsURL);
        });
    }

    [Fact]
    public void Build_EarnedAndGameEventItems_SeparateSectionsAndCounts()
    {
        var inventory = new Inventory
        {
            EarnedDropRewards = new EarnedDropRewardConnection
            {
                Edges = new List<EarnedDropRewardEdge>
                {
                    new()
                    {
                        Node = new EarnedDropReward
                        {
                            Id = "earned-1",
                            Status = "CLAIMED",
                            Item = new DropsReward { Name = "Earned Reward" },
                            Campaign = new DropsCampaign
                            {
                                Id = "earned-campaign",
                                Name = "Earned Campaign",
                                Game = new Game { DisplayName = "Earned Game" }
                            }
                        }
                    }
                }
            },
            GameEventDropsConnection = new UserDropRewardConnection
            {
                Edges = new List<UserDropRewardEdge>
                {
                    new()
                    {
                        Node = new UserDropReward { Id = "event-1", Name = "Event One", IsConnected = true, TotalCount = 1 }
                    },
                    new()
                    {
                        Node = new UserDropReward { Id = "event-2", Name = "Event Two", IsConnected = false, TotalCount = 2 }
                    }
                }
            }
        };

        var items = InventoryViewBuilder.Build(inventory);

        Assert.Equal(3, items.Count);
        var earned = items.Where(item => item.Section == InventoryViewSection.Earned).ToList();
        var gameEvents = items.Where(item => item.Section == InventoryViewSection.GameEvents).ToList();
        var earnedItem = Assert.Single(earned);
        Assert.Equal("earned-1", earnedItem.Id);
        Assert.Equal(new[] { "event-1", "event-2" }, gameEvents.Select(item => item.Id));
        Assert.All(gameEvents, item =>
        {
            Assert.Equal("Game events", item.GameName);
            Assert.Equal("Game event drops", item.CampaignName);
        });

        Assert.Equal(1, InventoryViewBuilder.CountCampaigns(items, InventoryViewSection.Earned));
        Assert.Equal(1, InventoryViewBuilder.CountDrops(items, InventoryViewSection.Earned));
        Assert.Equal(1, InventoryViewBuilder.CountCampaigns(items, InventoryViewSection.GameEvents));
        Assert.Equal(2, InventoryViewBuilder.CountDrops(items, InventoryViewSection.GameEvents));
        Assert.Equal(0, InventoryViewBuilder.CountCampaigns(items, InventoryViewSection.InProgress));
        Assert.Equal(0, InventoryViewBuilder.CountDrops(items, InventoryViewSection.InProgress));
    }

    [Fact]
    public void Build_SortsInProgressThenEarnedThenGameEvents()
    {
        var inventory = new Inventory
        {
            GameEventDropsConnection = new UserDropRewardConnection
            {
                Edges = new List<UserDropRewardEdge>
                {
                    new()
                    {
                        Node = new UserDropReward { Id = "event-b", Name = "Event B", IsConnected = true, TotalCount = 1 }
                    },
                    new()
                    {
                        Node = new UserDropReward { Id = "event-a", Name = "Event A", IsConnected = true, TotalCount = 1 }
                    }
                }
            },
            EarnedDropRewards = new EarnedDropRewardConnection
            {
                Edges = new List<EarnedDropRewardEdge>
                {
                    new()
                    {
                        Node = new EarnedDropReward
                        {
                            Id = "earned-1",
                            Status = "CLAIMED",
                            Item = new DropsReward { Name = "Earned Reward" },
                            Campaign = new DropsCampaign { Name = "Campaign", Game = new Game { DisplayName = "Game" } }
                        }
                    }
                }
            },
            DropCampaignsInProgress = new List<DropCampaign>
            {
                new()
                {
                    Id = "campaign-1",
                    Name = "Campaign",
                    Game = new Game { DisplayName = "Game" },
                    TimeBasedDrops = new List<TimeBasedDrop>
                    {
                        new()
                        {
                            Id = "drop-1",
                            Name = "Drop",
                            RequiredMinutesWatched = 10,
                            BenefitEdges = new List<DropBenefitEdge>()
                        }
                    }
                }
            }
        };

        var items = InventoryViewBuilder.Build(inventory);

        Assert.Equal(4, items.Count);
        Assert.Equal(
            new[]
            {
                InventoryViewSection.InProgress,
                InventoryViewSection.Earned,
                InventoryViewSection.GameEvents,
                InventoryViewSection.GameEvents
            },
            items.Select(item => item.Section));
        Assert.Equal(new[] { "event-a", "event-b" }, items.Skip(2).Select(item => item.Id));
    }

    [Fact]
    public void Build_DuplicateGameEventIds_KeepsFirstItemOnly()
    {
        var inventory = new Inventory
        {
            GameEventDropsConnection = new UserDropRewardConnection
            {
                Edges = new List<UserDropRewardEdge>
                {
                    new()
                    {
                        Node = new UserDropReward { Id = "same-event", Name = "First Event", IsConnected = true, TotalCount = 1 }
                    },
                    new()
                    {
                        Node = new UserDropReward { Id = "same-event", Name = "Second Event", IsConnected = true, TotalCount = 1 }
                    }
                }
            }
        };

        var item = Assert.Single(InventoryViewBuilder.Build(inventory));

        Assert.Equal("same-event", item.Id);
        Assert.Equal("First Event", item.Name);
        Assert.Equal(InventoryViewSection.GameEvents, item.Section);
    }

    [Fact]
    public void CountCampaigns_AndCountDrops_GameEventsSectionCountsSeparately()
    {
        var items = new[]
        {
            new InventoryViewItem { Id = "e1", CampaignName = "Game event drops", Section = InventoryViewSection.GameEvents },
            new InventoryViewItem { Id = "e2", CampaignName = "Game event drops", Section = InventoryViewSection.GameEvents },
            new InventoryViewItem { Id = "earned", CampaignName = "Game event drops", Section = InventoryViewSection.Earned }
        };

        Assert.Equal(1, InventoryViewBuilder.CountCampaigns(items, InventoryViewSection.GameEvents));
        Assert.Equal(2, InventoryViewBuilder.CountDrops(items, InventoryViewSection.GameEvents));
        Assert.Equal(1, InventoryViewBuilder.CountCampaigns(items, InventoryViewSection.Earned));
        Assert.Equal(1, InventoryViewBuilder.CountDrops(items, InventoryViewSection.Earned));
    }

    [Fact]
    public void CountCampaigns_NullEmptyOrNullElements_ReturnsZero_ForGameEvents()
    {
        Assert.Equal(0, InventoryViewBuilder.CountCampaigns(null!, InventoryViewSection.GameEvents));
        Assert.Equal(0, InventoryViewBuilder.CountDrops(null!, InventoryViewSection.GameEvents));
        Assert.Equal(0, InventoryViewBuilder.CountDrops(new InventoryViewItem[] { null! }, InventoryViewSection.GameEvents));
    }

    [Fact]
    public void CountCampaigns_MultipleDropsOfOneCampaign_CountsOneCampaignAndAllDrops()
    {
        var items = new[]
        {
            new InventoryViewItem { Id = "d1", CampaignId = "camp-1", CampaignName = "Campaign", Section = InventoryViewSection.InProgress },
            new InventoryViewItem { Id = "d2", CampaignId = "camp-1", CampaignName = "Campaign", Section = InventoryViewSection.InProgress },
            new InventoryViewItem { Id = "d3", CampaignId = "camp-1", CampaignName = "Campaign", Section = InventoryViewSection.InProgress }
        };

        Assert.Equal(1, InventoryViewBuilder.CountCampaigns(items, InventoryViewSection.InProgress));
        Assert.Equal(3, InventoryViewBuilder.CountDrops(items, InventoryViewSection.InProgress));
    }

    [Fact]
    public void CountCampaigns_NullEmptyOrNullElements_ReturnsZero()
    {
        Assert.Equal(0, InventoryViewBuilder.CountCampaigns(Array.Empty<InventoryViewItem>(), InventoryViewSection.InProgress));
        Assert.Equal(0, InventoryViewBuilder.CountCampaigns(null!, InventoryViewSection.InProgress));
        Assert.Equal(0, InventoryViewBuilder.CountCampaigns(new InventoryViewItem[] { null! }, InventoryViewSection.Earned));
        Assert.Equal(0, InventoryViewBuilder.CountDrops(Array.Empty<InventoryViewItem>(), InventoryViewSection.Earned));
        Assert.Equal(0, InventoryViewBuilder.CountDrops(null!, InventoryViewSection.Earned));
        Assert.Equal(0, InventoryViewBuilder.CountDrops(new InventoryViewItem[] { null! }, InventoryViewSection.InProgress));
    }

    [Fact]
    public void CountCampaigns_DuplicateIdsWithDifferentCasing_CountsOnce()
    {
        var items = new[]
        {
            new InventoryViewItem { Id = "d1", CampaignId = "Camp-ABC", Section = InventoryViewSection.InProgress },
            new InventoryViewItem { Id = "d2", CampaignId = "camp-abc", Section = InventoryViewSection.InProgress }
        };

        Assert.Equal(1, InventoryViewBuilder.CountCampaigns(items, InventoryViewSection.InProgress));
        Assert.Equal(2, InventoryViewBuilder.CountDrops(items, InventoryViewSection.InProgress));
    }

    [Fact]
    public void CountCampaigns_MissingOrWhitespaceCampaignId_UsesCaseInsensitiveNameFallback()
    {
        var items = new[]
        {
            new InventoryViewItem { Id = "d1", CampaignId = null, CampaignName = "Alpha Campaign", Section = InventoryViewSection.InProgress },
            new InventoryViewItem { Id = "d2", CampaignId = "", CampaignName = "alpha campaign", Section = InventoryViewSection.InProgress },
            new InventoryViewItem { Id = "d3", CampaignId = "   ", CampaignName = "ALPHA CAMPAIGN", Section = InventoryViewSection.InProgress },
            new InventoryViewItem { Id = "d4", CampaignId = null, CampaignName = "Beta Campaign", Section = InventoryViewSection.InProgress }
        };

        Assert.Equal(2, InventoryViewBuilder.CountCampaigns(items, InventoryViewSection.InProgress));
        Assert.Equal(4, InventoryViewBuilder.CountDrops(items, InventoryViewSection.InProgress));
    }

    [Fact]
    public void CountCampaigns_IdKeyAndNameFallbackKey_DoNotCollide()
    {
        var items = new[]
        {
            new InventoryViewItem { Id = "d1", CampaignId = "same", CampaignName = "Same", Section = InventoryViewSection.InProgress },
            new InventoryViewItem { Id = "d2", CampaignId = null, CampaignName = "same", Section = InventoryViewSection.InProgress }
        };

        Assert.Equal(2, InventoryViewBuilder.CountCampaigns(items, InventoryViewSection.InProgress));
    }

    [Fact]
    public void CountCampaigns_CampaignLevelItemCountsAsCampaignButNotAsDrop()
    {
        var items = new[]
        {
            new InventoryViewItem { Id = "camp-1", CampaignId = "camp-1", Section = InventoryViewSection.InProgress, IsCampaignLevel = true },
            new InventoryViewItem { Id = "d1", CampaignId = "camp-1", Section = InventoryViewSection.InProgress },
            new InventoryViewItem { Id = "d2", CampaignId = "camp-2", Section = InventoryViewSection.InProgress }
        };

        Assert.Equal(2, InventoryViewBuilder.CountCampaigns(items, InventoryViewSection.InProgress));
        Assert.Equal(2, InventoryViewBuilder.CountDrops(items, InventoryViewSection.InProgress));
    }

    [Fact]
    public void CountCampaigns_AndCountDrops_OnlyIncludeRequestedSection()
    {
        var items = new[]
        {
            new InventoryViewItem { Id = "d1", CampaignId = "camp-in-progress", Section = InventoryViewSection.InProgress },
            new InventoryViewItem { Id = "e1", CampaignId = "camp-earned-1", Section = InventoryViewSection.Earned },
            new InventoryViewItem { Id = "e2", CampaignId = "camp-earned-1", Section = InventoryViewSection.Earned },
            new InventoryViewItem { Id = "e3", CampaignId = "camp-earned-2", Section = InventoryViewSection.Earned, IsCampaignLevel = true }
        };

        Assert.Equal(1, InventoryViewBuilder.CountCampaigns(items, InventoryViewSection.InProgress));
        Assert.Equal(1, InventoryViewBuilder.CountDrops(items, InventoryViewSection.InProgress));
        Assert.Equal(2, InventoryViewBuilder.CountCampaigns(items, InventoryViewSection.Earned));
        Assert.Equal(2, InventoryViewBuilder.CountDrops(items, InventoryViewSection.Earned));
    }
}
