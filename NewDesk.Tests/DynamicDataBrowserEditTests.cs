using NewDesk.Dialogs;
using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Services.DynamicData;
using Xunit;

namespace NewDesk.Tests;

public sealed class DynamicDataBrowserEditTests
{
    [Fact]
    public void BrowserEdit_OffersBrowserBasicAndAdvancedChoices()
    {
        Assert.True(Enum.IsDefined(EditDynamicDataChoice.BrowserSelection));
        Assert.True(Enum.IsDefined(EditDynamicDataChoice.Basic));
        Assert.True(Enum.IsDefined(EditDynamicDataChoice.Advanced));
    }

    [Fact]
    public void InitialUrl_PrefersSourcePageThenRecipeThenLegacyUrl()
    {
        var source = new DynamicDataSource
        {
            SourcePageUrl = "https://page.example/value",
            Url = "https://legacy.example/value",
            Recipe = new DynamicExtractionRecipe { RequestUrl = "https://api.example/value" }
        };

        Assert.Equal("https://page.example/value", DynamicDataSourceEditService.ResolveBrowserInitialUrl(source));
        source.SourcePageUrl = null;
        Assert.Equal("https://api.example/value", DynamicDataSourceEditService.ResolveBrowserInitialUrl(source));
        source.Recipe = null;
        Assert.Equal("https://legacy.example/value", DynamicDataSourceEditService.ResolveBrowserInitialUrl(source));
    }

    [Fact]
    public void BrowserReplacement_PreservesIdentityAndNeverCarriesHeaders()
    {
        var original = new DynamicDataSource
        {
            Id = "bound-source",
            Name = "Old",
            Headers = new() { ["Authorization"] = "old-token" },
            SecretHeaders = new() { ["Cookie"] = "vault:key" },
            LastError = "old error",
            LastErrorTime = DateTime.Now
        };
        var reviewed = new DynamicDataSource
        {
            Id = "new-id",
            Name = "New",
            SourcePageUrl = "https://new.example",
            Headers = new() { ["X-Leak"] = "no" },
            SecretHeaders = new() { ["Authorization"] = "no" },
            LastCachedValue = "42"
        };

        DynamicDataSource replacement = DynamicDataSourceEditService.PrepareBrowserReplacement(original, reviewed);

        Assert.Equal("bound-source", replacement.Id);
        Assert.Equal("New", replacement.Name);
        Assert.Empty(replacement.Headers);
        Assert.Empty(replacement.SecretHeaders);
        Assert.Null(replacement.LastError);
        Assert.Null(replacement.LastErrorTime);
        Assert.Equal("old-token", original.Headers["Authorization"]);
        Assert.Equal("old error", original.LastError);
    }

    [Fact]
    public void Clone_AllowsTransactionalEditingWithoutMutatingOriginal()
    {
        var original = new DynamicDataSource { Id = "same", Name = "Before", FormatPrefix = "¥" };

        DynamicDataSource draft = DynamicDataSourceEditService.Clone(original);
        draft.Name = "After";
        draft.FormatPrefix = "$";

        Assert.Equal("Before", original.Name);
        Assert.Equal("¥", original.FormatPrefix);
        Assert.Equal("same", draft.Id);
    }
}
