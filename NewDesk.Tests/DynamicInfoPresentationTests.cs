using NewDesk.Dialogs;
using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Services;
using NewDesk.Views;
using Xunit;

namespace NewDesk.Tests;

public sealed class DynamicInfoPresentationTests
{
    [Fact]
    public void AddDialog_ExposesThreeIntentBasedChoices()
    {
        AddDynamicDataChoice[] expected =
        [
            AddDynamicDataChoice.Weather,
            AddDynamicDataChoice.WebSelection,
            AddDynamicDataChoice.AdvancedApi
        ];

        Assert.All(expected, choice => Assert.True(Enum.IsDefined(choice)));
        Assert.Equal(4, Enum.GetValues<AddDynamicDataChoice>().Length);
    }

    [Fact]
    public void WeatherQuickAdd_CreatesVersionedRecipeWithoutLosingLegacyCompatibility()
    {
        DynamicDataSource source = BuiltInDynamicDataPresetFactory.CreateWeather("London");

        Assert.Equal("London 天气", source.Name);
        Assert.Equal("JsonPath", source.ExtractionType);
        Assert.Equal("$.current_condition[0].temp_C", source.ExtractionRule);
        Assert.NotNull(source.Recipe);
        Assert.Equal(DynamicDataAcquisitionKind.HttpApi, source.Recipe!.AcquisitionKind);
        Assert.Equal(DynamicDataExtractionKind.JsonPath, source.Recipe.ExtractionKind);
        Assert.Equal("wttr.in", new Uri(source.Recipe.RequestUrl).Host);
        Assert.Equal(30, source.RefreshIntervalMinutes);
    }

    [Fact]
    public void SourceCard_ShowsDomainValueAndHealthyStatusWithoutTechnicalRules()
    {
        var source = BuiltInDynamicDataPresetFactory.CreateWeather("London");
        source.LastCachedValue = "18°C";
        source.LastSuccessfulTime = DateTime.Now.AddMinutes(-12);
        source.Health = DynamicDataSourceHealth.Healthy;

        DynamicInfoView.SourceCardViewModel card = DynamicInfoView.SourceCardViewModel.Create(source);

        Assert.Equal("London 天气", card.Name);
        Assert.Equal("18°C", card.Value);
        Assert.Equal("wttr.in", card.Domain);
        Assert.Equal("12 分钟前", card.UpdatedText);
        Assert.Equal("正常", card.StatusText);
        Assert.DoesNotContain("JsonPath", card.Name + card.Value + card.Domain + card.StatusText);
    }

    [Theory]
    [InlineData(DynamicDataSourceHealth.Unknown, "尚未验证")]
    [InlineData(DynamicDataSourceHealth.Degraded, "暂用缓存")]
    [InlineData(DynamicDataSourceHealth.Broken, "需要修复")]
    [InlineData(DynamicDataSourceHealth.NeedsLogin, "需要登录")]
    public void SourceCard_MapsHealthToPlainLanguage(
        DynamicDataSourceHealth health,
        string expectedStatus)
    {
        var source = new DynamicDataSource
        {
            Name = "Price",
            Health = health,
            LastCachedValue = "123"
        };

        DynamicInfoView.SourceCardViewModel card = DynamicInfoView.SourceCardViewModel.Create(source);

        Assert.Equal(expectedStatus, card.StatusText);
    }

    [Fact]
    public void LegacyWallpaperApiReferencesRemainVisibleAfterDynamicSourcesAreEmpty()
    {
        var legacy = new TextElementState
        {
            DynamicType = "Api", Text = "今日金价：{API数据}", ApiUrl = "https://example.com/gold"
        };
        var wallpaper = new WallpaperState { Name = "桌面一", TextElements = [legacy] };

        LegacyWallpaperApiReference reference = Assert.Single(LegacyWallpaperApiService.Find([wallpaper]));

        Assert.Equal("桌面一", reference.Wallpaper.Name);
        Assert.Equal("example.com", reference.EndpointHost);
        Assert.Contains("今日金价", reference.DisplayText);
    }

    [Fact]
    public void RemovingLegacyApiOnlyRemovesTheSelectedEmbeddedElement()
    {
        var legacy = new TextElementState { DynamicType = "Api", Text = "{API数据}" };
        var regular = new TextElementState { Text = "保留文字" };
        var wallpaper = new WallpaperState { Name = "桌面一", TextElements = [legacy, regular] };
        var wallpapers = new List<WallpaperState> { wallpaper };

        Assert.True(LegacyWallpaperApiService.Remove(wallpapers, wallpaper.Name, legacy.Id));
        Assert.Same(regular, Assert.Single(wallpaper.TextElements));
    }
}
