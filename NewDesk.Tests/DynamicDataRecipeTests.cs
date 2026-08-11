using System.Net;
using System.Net.Http;
using System.Text.Json;
using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Services;
using NewDesk.Services.DynamicData;
using Xunit;

namespace NewDesk.Tests;

public sealed class DynamicDataRecipeTests
{
    [Fact]
    public void LegacyAdapter_MapsJsonPathWithoutMutatingSource()
    {
        var source = new DynamicDataSource
        {
            Type = DynamicDataSourceType.Http,
            Url = "https://example.test/weather",
            Method = "GET",
            ExtractionType = "JsonPath",
            ExtractionRule = "$.current.temperature"
        };

        DynamicExtractionRecipe recipe = LegacyDynamicDataRecipeAdapter.Resolve(source);

        Assert.Null(source.Recipe);
        Assert.Equal(DynamicDataAcquisitionKind.HttpApi, recipe.AcquisitionKind);
        Assert.Equal(DynamicDataExtractionKind.JsonPath, recipe.ExtractionKind);
        Assert.Equal("https://example.test/weather", recipe.RequestUrl);
        Assert.Equal("$.current.temperature", recipe.JsonPath);
    }

    [Fact]
    public void LegacyAdapter_MapsAiTextAndWebPageKinds()
    {
        var ai = LegacyDynamicDataRecipeAdapter.Resolve(new DynamicDataSource
        {
            Type = DynamicDataSourceType.AiText,
            ExtractionType = "Raw"
        });
        var web = LegacyDynamicDataRecipeAdapter.Resolve(new DynamicDataSource
        {
            Type = DynamicDataSourceType.WebPage,
            Url = "https://example.test",
            ExtractionType = "Raw"
        });

        Assert.Equal(DynamicDataAcquisitionKind.AiText, ai.AcquisitionKind);
        Assert.Equal(DynamicDataAcquisitionKind.StaticHtml, web.AcquisitionKind);
    }

    [Fact]
    public void RecipeSerialization_PreservesLegacyFieldsAndVersionedRecipe()
    {
        var source = new DynamicDataSource
        {
            Url = "https://legacy.example.test/data",
            ExtractionType = "Regex",
            ExtractionRule = "value=(.*)",
            Recipe = new DynamicExtractionRecipe
            {
                AcquisitionKind = DynamicDataAcquisitionKind.HttpApi,
                ExtractionKind = DynamicDataExtractionKind.JsonPath,
                RequestUrl = "https://api.example.test/data",
                JsonPath = "$.value"
            }
        };

        string json = JsonSerializer.Serialize(source);
        DynamicDataSource restored = JsonSerializer.Deserialize<DynamicDataSource>(json)!;

        Assert.Equal("https://legacy.example.test/data", restored.Url);
        Assert.Equal("Regex", restored.ExtractionType);
        Assert.Equal(1, restored.Recipe!.Version);
        Assert.Equal("https://api.example.test/data", restored.Recipe.RequestUrl);
        Assert.Equal("$.value", restored.Recipe.JsonPath);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/secret.txt")]
    [InlineData("data:text/plain,value")]
    public void RecipeValidator_RejectsNonHttpNavigation(string url)
    {
        var recipe = RawHttpRecipe(url);

        DynamicExtractionRecipeValidationResult result = DynamicExtractionRecipeValidator.Validate(recipe);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("HTTP", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void RecipeValidator_RejectsPostAndMissingExtractionRules()
    {
        var recipe = new DynamicExtractionRecipe
        {
            RequestUrl = "https://example.test/data",
            Method = "POST",
            ExtractionKind = DynamicDataExtractionKind.CssAttribute
        };

        DynamicExtractionRecipeValidationResult result = DynamicExtractionRecipeValidator.Validate(recipe);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("GET"));
        Assert.Contains(result.Errors, error => error.Contains("CSS"));
        Assert.Contains(result.Errors, error => error.Contains("属性名称"));
    }

    [Fact]
    public async Task Router_UsesResolvedRecipeKindWithoutPersistingMigration()
    {
        var httpFetcher = new RecordingFetcher(DynamicDataAcquisitionKind.HttpApi, "18°C");
        var aiFetcher = new RecordingFetcher(DynamicDataAcquisitionKind.AiText, "专注");
        var router = new DynamicDataFetcherRouter([httpFetcher, aiFetcher]);
        var source = new DynamicDataSource
        {
            Type = DynamicDataSourceType.Http,
            Url = "https://example.test/weather",
            ExtractionType = "Raw"
        };

        DynamicFetchResult result = await router.FetchAsync(source);

        Assert.True(result.Success);
        Assert.Equal("18°C", result.Value);
        Assert.Equal(1, httpFetcher.CallCount);
        Assert.Equal(0, aiFetcher.CallCount);
        Assert.Null(source.Recipe);
    }

    [Fact]
    public async Task Router_ReturnsFailureWhenFetcherIsNotRegistered()
    {
        var router = new DynamicDataFetcherRouter([]);
        var source = new DynamicDataSource
        {
            Recipe = new DynamicExtractionRecipe
            {
                AcquisitionKind = DynamicDataAcquisitionKind.BrowserDom,
                ExtractionKind = DynamicDataExtractionKind.CssText,
                RequestUrl = "https://example.test",
                CssSelectors = ["#temperature"]
            }
        };

        DynamicFetchResult result = await router.FetchAsync(source);

        Assert.False(result.Success);
        Assert.Contains("BrowserDom", result.Error);
    }

    [Fact]
    public async Task ExplicitHttpRecipe_DrivesRequestAndExtraction()
    {
        string? requestedUrl = null;
        DynamicDataService.HttpSenderOverride = request =>
        {
            requestedUrl = request.RequestUri?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"newValue\":42}")
            });
        };

        try
        {
            var source = new DynamicDataSource
            {
                Url = "https://legacy.example.test/data",
                ExtractionType = "JsonPath",
                ExtractionRule = "$.legacyValue",
                Recipe = new DynamicExtractionRecipe
                {
                    AcquisitionKind = DynamicDataAcquisitionKind.HttpApi,
                    ExtractionKind = DynamicDataExtractionKind.JsonPath,
                    RequestUrl = "https://api.example.test/data",
                    JsonPath = "$.newValue"
                }
            };

            DynamicDataTestResult result = await DynamicDataService.TestSourceAsync(source);

            Assert.True(result.Success, result.Error);
            Assert.Equal("42", result.Value);
            Assert.Equal("https://api.example.test/data", requestedUrl);
        }
        finally
        {
            DynamicDataService.HttpSenderOverride = null;
        }
    }

    [Fact]
    public async Task LegacyPost_RemainsCompatibleWithoutAllowingPostRecipes()
    {
        HttpMethod? requestedMethod = null;
        DynamicDataService.HttpSenderOverride = request =>
        {
            requestedMethod = request.Method;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("legacy")
            });
        };

        try
        {
            var source = new DynamicDataSource
            {
                Url = "https://legacy.example.test/data",
                Method = "POST",
                ExtractionType = "Raw"
            };

            DynamicDataTestResult result = await DynamicDataService.TestSourceAsync(source);

            Assert.True(result.Success, result.Error);
            Assert.Equal(HttpMethod.Post, requestedMethod);
            Assert.Null(source.Recipe);
        }
        finally
        {
            DynamicDataService.HttpSenderOverride = null;
        }
    }

    private static DynamicExtractionRecipe RawHttpRecipe(string url) => new()
    {
        AcquisitionKind = DynamicDataAcquisitionKind.HttpApi,
        ExtractionKind = DynamicDataExtractionKind.Raw,
        RequestUrl = url
    };

    private sealed class RecordingFetcher(
        DynamicDataAcquisitionKind acquisitionKind,
        string value) : IDynamicDataFetcher
    {
        public DynamicDataAcquisitionKind AcquisitionKind { get; } = acquisitionKind;
        public int CallCount { get; private set; }

        public Task<DynamicFetchResult> FetchAsync(
            DynamicDataSource source,
            CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(DynamicFetchResult.Succeeded(value));
        }
    }
}
