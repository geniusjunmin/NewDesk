using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NewDesk.Models;

namespace NewDesk.Services;

public sealed class DynamicDataRefreshCoordinator : IDisposable
{
    private readonly WallpaperState _state;
    private readonly List<DynamicDataSource> _sources;
    private readonly Dictionary<string, string> _sourceValues;
    private readonly Dictionary<Guid, string> _legacyValues;
    private readonly object _valueLock = new();
    private readonly CancellationTokenSource _cancellation = new();
    private readonly List<Task> _tasks = new();
    private DateTime _lastPublishUtc = DateTime.MinValue;
    private DateTime _lastCachePersistUtc = DateTime.UtcNow;
    private bool _publishScheduled;
    private bool _started;

    public event Action<WallpaperRenderContext>? ContextChanged;

    public DynamicDataRefreshCoordinator(
        WallpaperState state,
        IEnumerable<DynamicDataSource> sources,
        WallpaperRenderContext? initialContext = null)
    {
        _state = state;
        _sources = sources
            .Where(source => state.TextElements.Any(element =>
                element.IsVisible && string.Equals(element.DataSourceId, source.Id, StringComparison.OrdinalIgnoreCase)))
            .GroupBy(source => source.Id, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
        _sourceValues = initialContext?.DataSourceValues
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase)
            ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        _legacyValues = initialContext?.LegacyApiValues.ToDictionary(pair => pair.Key, pair => pair.Value)
            ?? new Dictionary<Guid, string>();
    }

    public void Start()
    {
        if (_started || _cancellation.IsCancellationRequested) return;
        _started = true;
        foreach (var source in _sources.Where(IsPushSource))
            _tasks.Add(Task.Run(() => RunPushSourceAsync(source, _cancellation.Token)));
        bool hasPolling = _sources.Any(source => !IsPushSource(source)) ||
                          _state.TextElements.Any(element =>
                              element.IsVisible && element.DynamicType == "Api" && !string.IsNullOrWhiteSpace(element.ApiUrl));
        if (hasPolling)
            _tasks.Add(Task.Run(() => RunPollingLoopAsync(_cancellation.Token)));
        bool hasClockText = _state.TextElements.Any(element =>
            element.IsVisible && element.DynamicType is ("GregorianDate" or "LunarDate" or "DayOfWeek"));
        if (hasClockText)
            _tasks.Add(Task.Run(() => RunClockInvalidationLoopAsync(_cancellation.Token)));
    }

    public static DynamicDataUpdateMode ResolveUpdateMode(DynamicDataSource source)
    {
        if (source.Type == DynamicDataSourceType.AiText) return DynamicDataUpdateMode.HttpPolling;
        if (source.UpdateMode != DynamicDataUpdateMode.Auto) return source.UpdateMode;
        if (Uri.TryCreate(source.Url, UriKind.Absolute, out var uri) &&
            (uri.Scheme.Equals("ws", StringComparison.OrdinalIgnoreCase) ||
             uri.Scheme.Equals("wss", StringComparison.OrdinalIgnoreCase)))
            return DynamicDataUpdateMode.WebSocket;
        return DynamicDataUpdateMode.HttpPolling;
    }

    public static TimeSpan GetBaseInterval(DynamicDataSource source)
    {
        if (source.Type == DynamicDataSourceType.AiText)
            return TimeSpan.FromMinutes(Math.Max(1, source.RefreshIntervalMinutes));
        return TimeSpan.FromSeconds(Math.Max(2, source.RefreshIntervalSeconds));
    }

    public static TimeSpan GetBackoffInterval(TimeSpan baseInterval, int consecutiveFailures)
    {
        if (consecutiveFailures <= 0) return baseInterval;
        double multiplier = Math.Pow(2, Math.Min(10, consecutiveFailures));
        return TimeSpan.FromSeconds(Math.Min(300, Math.Max(2, baseInterval.TotalSeconds * multiplier)));
    }

    private bool IsPushSource(DynamicDataSource source) =>
        ResolveUpdateMode(source) is DynamicDataUpdateMode.ServerSentEvents or DynamicDataUpdateMode.WebSocket;

    private async Task RunPollingLoopAsync(CancellationToken cancellationToken)
    {
        var polling = _sources.Where(source => !IsPushSource(source))
            .Select(source => new PollingSource(source, InitialDue(source.Id), GetBaseInterval(source)))
            .ToList();
        var legacy = CreateLegacyPollingEntries();

        while (!cancellationToken.IsCancellationRequested)
        {
            DateTime now = DateTime.UtcNow;
            var dueSources = polling.Where(item => item.NextAttemptUtc <= now).ToList();
            var dueLegacy = legacy.Where(item => item.NextAttemptUtc <= now).ToList();
            if (dueSources.Count > 0 || dueLegacy.Count > 0)
            {
                await Task.WhenAll(
                    dueSources.Select(item => PollSourceAsync(item, cancellationToken))
                        .Concat(dueLegacy.Select(item => PollLegacyAsync(item, cancellationToken))));
                continue;
            }

            DateTime next = polling.Select(item => item.NextAttemptUtc)
                .Concat(legacy.Select(item => item.NextAttemptUtc))
                .DefaultIfEmpty(now.AddSeconds(30))
                .Min();
            TimeSpan delay = next - now;
            if (delay < TimeSpan.FromMilliseconds(250)) delay = TimeSpan.FromMilliseconds(250);
            if (delay > TimeSpan.FromSeconds(30)) delay = TimeSpan.FromSeconds(30);
            await Task.Delay(delay, cancellationToken);
        }
    }

    private DateTime InitialDue(string sourceId)
    {
        lock (_valueLock)
            return _sourceValues.ContainsKey(sourceId) ? DateTime.UtcNow.AddSeconds(1) : DateTime.UtcNow;
    }

    private List<LegacyPollingSource> CreateLegacyPollingEntries()
    {
        return _state.TextElements
            .Where(element => element.IsVisible && element.DynamicType == "Api" && !string.IsNullOrWhiteSpace(element.ApiUrl))
            .GroupBy(element => string.Join("\u001f", element.ApiUrl, element.ApiRegex, element.ApiFormatting,
                element.ApiPrefix, element.ApiSuffix, element.ApiTransformScript), StringComparer.Ordinal)
            .Select(group => new LegacyPollingSource(
                group.First(),
                group.Select(element => element.Id).ToList(),
                DateTime.UtcNow.AddSeconds(_legacyValues.Keys.Any(group.Select(element => element.Id).Contains) ? 1 : 0),
                TimeSpan.FromSeconds(Math.Max(2, group.Min(element => element.ApiRefreshIntervalSeconds)))))
            .ToList();
    }

    private async Task PollSourceAsync(PollingSource polling, CancellationToken cancellationToken)
    {
        var result = await DynamicDataService.FetchRuntimeValueAsync(polling.Source, cancellationToken);
        if (result.Success)
        {
            polling.Failures = 0;
            UpdateSourceValue(polling.Source.Id, result.Value);
        }
        else
        {
            polling.Failures++;
        }
        polling.NextAttemptUtc = DateTime.UtcNow + GetBackoffInterval(polling.BaseInterval, polling.Failures);
    }

    private async Task PollLegacyAsync(LegacyPollingSource polling, CancellationToken cancellationToken)
    {
        TextElementState element = polling.Element;
        string value = await WallpaperService.FetchLegacyApiValueAsync(
            element.ApiUrl!, element.ApiRegex, element.ApiFormatting, element.ApiPrefix,
            element.ApiSuffix, element.ApiTransformScript, cancellationToken);
        bool success = value is not "(API Fail)" and not "(Regex Fail)";
        polling.Failures = success ? 0 : polling.Failures + 1;
        if (success) UpdateLegacyValues(polling.ElementIds, value);
        polling.NextAttemptUtc = DateTime.UtcNow + GetBackoffInterval(polling.BaseInterval, polling.Failures);
    }

    private async Task RunPushSourceAsync(DynamicDataSource source, CancellationToken cancellationToken)
    {
        int failures = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await DynamicDataService.RunPushStreamAsync(source, result =>
                {
                    if (result.Success)
                    {
                        failures = 0;
                        UpdateSourceValue(source.Id, result.Value);
                    }
                    return Task.CompletedTask;
                }, cancellationToken);
                failures++;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                failures++;
                AppDataPath.LogError($"Dynamic push stream ({source.Name})", ex);
            }

            await Task.Delay(GetBackoffInterval(TimeSpan.FromSeconds(2), failures), cancellationToken);
        }
    }

    private async Task RunClockInvalidationLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            DateTime now = DateTime.Now;
            DateTime nextMinute = new(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, now.Kind);
            nextMinute = nextMinute.AddMinutes(1);
            await Task.Delay(nextMinute - now, cancellationToken);
            RequestPublish(force: true);
        }
    }

    private void UpdateSourceValue(string sourceId, string value)
    {
        bool changed;
        lock (_valueLock)
        {
            changed = !_sourceValues.TryGetValue(sourceId, out string? current) || current != value;
            if (changed) _sourceValues[sourceId] = value;
        }
        if (changed) RequestPublish();
        if (changed) PersistCacheIfDue();
    }

    private void UpdateLegacyValues(IEnumerable<Guid> elementIds, string value)
    {
        bool changed = false;
        lock (_valueLock)
        {
            foreach (Guid id in elementIds)
            {
                if (!_legacyValues.TryGetValue(id, out string? current) || current != value)
                {
                    _legacyValues[id] = value;
                    changed = true;
                }
            }
        }
        if (changed) RequestPublish();
    }

    private void PersistCacheIfDue()
    {
        if (DateTime.UtcNow - _lastCachePersistUtc < TimeSpan.FromMinutes(5)) return;
        _lastCachePersistUtc = DateTime.UtcNow;
        var result = DynamicDataService.PersistRuntimeCache();
        if (!result.IsSuccess && result.Exception != null)
            AppDataPath.LogError("Dynamic runtime cache persistence", result.Exception);
    }

    private void RequestPublish(bool force = false)
    {
        TimeSpan delay;
        lock (_valueLock)
        {
            delay = force ? TimeSpan.Zero : TimeSpan.FromMilliseconds(500) - (DateTime.UtcNow - _lastPublishUtc);
            if (delay <= TimeSpan.Zero)
            {
                _lastPublishUtc = DateTime.UtcNow;
            }
            else
            {
                if (_publishScheduled) return;
                _publishScheduled = true;
            }
        }

        if (delay <= TimeSpan.Zero)
        {
            PublishSnapshot();
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delay, _cancellation.Token);
                lock (_valueLock)
                {
                    _publishScheduled = false;
                    _lastPublishUtc = DateTime.UtcNow;
                }
                PublishSnapshot();
            }
            catch (OperationCanceledException) { }
        });
    }

    private void PublishSnapshot()
    {
        WallpaperRenderContext snapshot;
        lock (_valueLock)
        {
            snapshot = new WallpaperRenderContext
            {
                DataSourceValues = new Dictionary<string, string>(_sourceValues, StringComparer.OrdinalIgnoreCase),
                LegacyApiValues = new Dictionary<Guid, string>(_legacyValues)
            };
        }
        ContextChanged?.Invoke(snapshot);
    }

    public void Dispose()
    {
        _cancellation.Cancel();
        _cancellation.Dispose();
    }

    private sealed class PollingSource(DynamicDataSource source, DateTime nextAttemptUtc, TimeSpan baseInterval)
    {
        public DynamicDataSource Source { get; } = source;
        public DateTime NextAttemptUtc { get; set; } = nextAttemptUtc;
        public TimeSpan BaseInterval { get; } = baseInterval;
        public int Failures { get; set; }
    }

    private sealed class LegacyPollingSource(
        TextElementState element,
        IReadOnlyList<Guid> elementIds,
        DateTime nextAttemptUtc,
        TimeSpan baseInterval)
    {
        public TextElementState Element { get; } = element;
        public IReadOnlyList<Guid> ElementIds { get; } = elementIds;
        public DateTime NextAttemptUtc { get; set; } = nextAttemptUtc;
        public TimeSpan BaseInterval { get; } = baseInterval;
        public int Failures { get; set; }
    }
}
