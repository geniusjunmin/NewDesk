using System.Text.Json;
using NewDesk.Models;
using NewDesk.Models.Ai;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services;
using NewDesk.Services.Ai;
using NewDesk.Services.Ai.Configuration;
using Xunit;

namespace NewDesk.Tests;

public sealed class WallpaperLayoutOptimizationTests
{
    [Fact]
    public async Task Optimize_SendsEveryStableElementIdAndGeometry()
    {
        var wallpaper = Wallpaper();
        var client = new FakeClient(ValidResponse(wallpaper));
        var service = new WallpaperLayoutOptimizationService(client);

        var result = await service.OptimizeAsync(wallpaper, LocalProvider());

        Assert.True(result.IsSuccess);
        var request = Assert.Single(client.Requests);
        Assert.All(wallpaper.TextElements, element =>
        {
            Assert.Contains(element.Id.ToString("D"), request.UserPrompt);
            Assert.Contains(element.FontSize.ToString(System.Globalization.CultureInfo.InvariantCulture), request.UserPrompt);
        });
        Assert.DoesNotContain("C:\\", request.UserPrompt, StringComparison.OrdinalIgnoreCase);
        Assert.False(request.EnableTools);
        Assert.Equal(0.15, request.Temperature);
    }

    [Fact]
    public async Task OptimizeOnly_PreservesAllElementIds()
    {
        var wallpaper = Wallpaper();
        string originalText = wallpaper.TextElements[1].Text;
        string? originalType = wallpaper.TextElements[1].DynamicType;
        var client = new FakeClient(ValidResponse(wallpaper));

        var result = await new WallpaperLayoutOptimizationService(client).OptimizeAsync(wallpaper, LocalProvider());

        Assert.True(result.IsSuccess);
        Assert.False(result.UsedLocalFallback);
        Assert.Equal(wallpaper.TextElements.Count, result.Draft!.TextElements.Count);
        Assert.Equal(originalText, result.Draft.TextElements[1].Text);
        Assert.Equal(originalType, result.Draft.TextElements[1].DynamicType);
        Assert.Equal(wallpaper.TextElements.Select(element => element.Id), result.Draft.TextElements.Select(element => element.Id));
        Assert.NotEqual(wallpaper.TextElements[0].FontSize, result.Draft.TextElements[0].FontSize);
        Assert.All(result.Draft.TextElements, element =>
        {
            Assert.InRange(element.X, 0, result.Draft.DesignWidth);
            Assert.InRange(element.Y, 0, result.Draft.DesignHeight);
        });
    }

    [Fact]
    public async Task OptimizeOnly_PreservesTextAndDataSource()
    {
        var wallpaper = Wallpaper();
        wallpaper.TextElements[1].DynamicType = "DataSource";
        wallpaper.TextElements[1].DataSourceId = "weather";
        var client = new FakeClient(ValidResponse(wallpaper));

        WallpaperLayoutOptimizationResult result = await new WallpaperLayoutOptimizationService(client)
            .OptimizeAsync(wallpaper, LocalProvider());

        Assert.True(result.IsSuccess);
        Assert.Equal(wallpaper.TextElements.Select(element => element.Text), result.Draft!.TextElements.Select(element => element.Text));
        Assert.Equal(wallpaper.TextElements.Select(element => element.DynamicType), result.Draft.TextElements.Select(element => element.DynamicType));
        Assert.Equal(wallpaper.TextElements.Select(element => element.DataSourceId), result.Draft.TextElements.Select(element => element.DataSourceId));
    }

    [Fact]
    public async Task OptimizeOnly_DoesNotMoveLockedElement()
    {
        var wallpaper = Wallpaper();
        wallpaper.TextElements[0].IsLocked = true;
        double originalX = wallpaper.TextElements[0].X;
        double originalY = wallpaper.TextElements[0].Y;
        var client = new FakeClient(ValidResponse(wallpaper));

        WallpaperLayoutOptimizationResult result = await new WallpaperLayoutOptimizationService(client)
            .OptimizeAsync(wallpaper, LocalProvider());

        Assert.True(result.IsSuccess, result.Error);
        TextElementState locked = result.Draft!.TextElements.Single(element => element.IsLocked);
        Assert.Equal(originalX, locked.X);
        Assert.Equal(originalY, locked.Y);
    }

    [Fact]
    public async Task Optimize_InvalidResponsesUseLocalSafeFallbackAndStillModifyLayout()
    {
        var wallpaper = Wallpaper();
        var original = JsonSerializer.Serialize(wallpaper.TextElements);
        var client = new FakeClient("not json", "{\"elements\":[],\"summary\":\"bad\"}");

        var result = await new WallpaperLayoutOptimizationService(client).OptimizeAsync(wallpaper, LocalProvider());

        Assert.True(result.IsSuccess);
        Assert.True(result.UsedLocalFallback);
        Assert.Equal(2, result.ModelRequestCount);
        Assert.NotEqual(original, JsonSerializer.Serialize(result.Draft!.TextElements));
        Assert.Equal(wallpaper.TextElements.Select(element => element.Text), result.Draft.TextElements.Select(element => element.Text));
    }

    [Fact]
    public void ApplyPlan_UnknownOrDuplicateIdIsRejected()
    {
        var wallpaper = Wallpaper();
        var unknown = Plan(wallpaper);
        unknown.Elements[0].Id = Guid.NewGuid().ToString("D");
        Assert.Null(WallpaperLayoutOptimizationService.ApplyAndNormalize(wallpaper, unknown, null, out var unknownError));
        Assert.Contains("不存在", unknownError);

        var duplicate = Plan(wallpaper);
        duplicate.Elements[1].Id = duplicate.Elements[0].Id;
        Assert.Null(WallpaperLayoutOptimizationService.ApplyAndNormalize(wallpaper, duplicate, null, out var duplicateError));
        Assert.Contains("重复", duplicateError);
    }

    [Fact]
    public void DeterministicFallbackCreatesReadableNonOverlappingHierarchy()
    {
        var wallpaper = Wallpaper();

        var draft = WallpaperLayoutOptimizationService.CreateDeterministicLayout(wallpaper);
        var validation = NewDesk.Services.WallpaperLayoutValidator.Validate(draft);

        Assert.True(validation.IsValid, string.Join("; ", validation.Errors));
        Assert.True(draft.TextElements.Single(element => element.DynamicType == "GregorianDate").FontSize >
                    draft.TextElements.Single(element => element.DynamicType == null).FontSize);
    }

    [Fact]
    public void DeterministicFallback_FiveCrowdedElementsBecomeValid()
    {
        var wallpaper = new WallpaperState
        {
            DesignWidth = 1920,
            DesignHeight = 1080,
            TextElements =
            [
                Element("GregorianDate", "{公历日期}", 130),
                Element("LunarDate", "{农历日期}", 90),
                Element("DayOfWeek", "{星期}", 110),
                Element("Api", "{API数据}", 150),
                Element(null, "跟进驾照申请学习驾考英文", 12)
            ]
        };

        var draft = WallpaperLayoutOptimizationService.CreateDeterministicLayout(wallpaper);
        var validation = NewDesk.Services.WallpaperLayoutValidator.Validate(draft);

        Assert.True(validation.IsValid, string.Join("; ", validation.Errors));
        Assert.Equal(5, draft.TextElements.Count);
        Assert.All(draft.TextElements, element => Assert.InRange(element.FontSize, 18, 86));
    }

    [Fact]
    public void ApplyPlan_ScatteredCoordinatesBecomeOneAlignedColumn()
    {
        var wallpaper = new WallpaperState
        {
            DesignWidth = 1920,
            DesignHeight = 1080,
            TextElements =
            [
                new TextElementState { Text = "A much longer first line", X = 1400, Y = 420, FontSize = 30 },
                new TextElementState { Text = "Second", X = 1500, Y = 80, FontSize = 30 },
                new TextElementState { Text = "Third line", X = 1600, Y = 260, FontSize = 30 }
            ]
        };
        var plan = new WallpaperLayoutOptimizationPlan
        {
            Elements = wallpaper.TextElements.Select((element, index) => new WallpaperElementLayoutPatch
            {
                Id = element.Id.ToString("D"),
                X = 1300 + (index * 180),
                Y = 400 - (index * 130),
                FontSize = index == 0 ? 250 : 30,
                Alignment = "Right"
            }).ToList()
        };

        var draft = WallpaperLayoutOptimizationService.ApplyAndNormalize(wallpaper, plan, null, out var error);

        Assert.NotNull(draft);
        Assert.True(string.IsNullOrEmpty(error), error);
        Assert.All(draft!.TextElements, element => Assert.Equal("Right", element.Alignment));
        Assert.All(draft.TextElements, element => Assert.InRange(element.FontSize, 19, 65));
        var rightEdges = draft.TextElements
            .Select(element => element.X + WallpaperLayoutOptimizationService.MeasureForOptimization(element).Width)
            .ToList();
        Assert.InRange(rightEdges.Max() - rightEdges.Min(), 0, 1);

        var ordered = draft.TextElements.OrderBy(element => element.Y).ToList();
        for (int index = 1; index < ordered.Count; index++)
        {
            var previousSize = WallpaperLayoutOptimizationService.MeasureForOptimization(ordered[index - 1]);
            Assert.True(ordered[index].Y >= ordered[index - 1].Y + previousSize.Height + 9);
        }
    }

    [Fact]
    public void DynamicDataMeasurement_ReservesMoreWidthThanShortPlaceholder()
    {
        var element = new TextElementState
        {
            Text = "{API}",
            DynamicType = "Api",
            FontSize = 48
        };

        var reserved = WallpaperLayoutOptimizationService.MeasureForOptimization(element);
        var placeholder = WallpaperLayoutEngine.MeasureElement(element);

        Assert.True(reserved.Width > placeholder.Width);
    }

    private static WallpaperState Wallpaper() => new()
    {
        Name = "Current",
        DesignWidth = 1920,
        DesignHeight = 1080,
        TextElements =
        [
            new TextElementState
            {
                Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
                Text = "{公历日期}", DynamicType = "GregorianDate", X = 1400, Y = 100, FontSize = 120
            },
            new TextElementState
            {
                Id = Guid.Parse("22222222-2222-2222-2222-222222222222"),
                Text = "跟进驾照申请", DynamicType = null, X = 1410, Y = 120, FontSize = 12,
                DataSourceId = null
            }
        ]
    };

    private static string ValidResponse(WallpaperState wallpaper) => JsonSerializer.Serialize(Plan(wallpaper), new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    });

    private static WallpaperLayoutOptimizationPlan Plan(WallpaperState wallpaper) => new()
    {
        Summary = "Balanced layout",
        Elements =
        [
            new WallpaperElementLayoutPatch
            {
                Id = wallpaper.TextElements[0].Id.ToString("D"), X = 1250, Y = 100, FontSize = 72,
                FontFamily = "Microsoft YaHei", Color = "#FFFFFF", Alignment = "Right", ShadowEnabled = true
            },
            new WallpaperElementLayoutPatch
            {
                Id = wallpaper.TextElements[1].Id.ToString("D"), X = 1250, Y = 260, FontSize = 30,
                FontFamily = "Microsoft YaHei", Color = "#FFFFFF", Alignment = "Right", ShadowEnabled = true
            }
        ]
    };

    private static AiProviderConfig LocalProvider() => new()
    {
        Kind = AiProviderKind.Ollama,
        BaseUrl = "http://localhost:11434/v1",
        SelectedModel = "test-model",
        IsEnabled = true
    };

    private static TextElementState Element(string? type, string text, double size) => new()
    {
        DynamicType = type,
        Text = text,
        X = 1400,
        Y = 120,
        FontSize = size
    };

    private sealed class FakeClient(params string[] responses) : IAiWallpaperLayoutModelClient
    {
        private readonly Queue<string> _responses = new(responses);
        public List<AiTurnRequest> Requests { get; } = new();

        public Task<string> CompleteAsync(AiTurnRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(new AiTurnRequest
            {
                UserPrompt = request.UserPrompt,
                EnableTools = request.EnableTools,
                Temperature = request.Temperature
            });
            return Task.FromResult(_responses.Dequeue());
        }
    }
}
