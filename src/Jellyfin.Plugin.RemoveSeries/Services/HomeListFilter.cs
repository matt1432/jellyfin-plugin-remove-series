using Jellyfin.Plugin.RemoveSeries.Helpers;
using Jellyfin.Plugin.RemoveSeries.Models;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Querying;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.RemoveSeries.Services;

public sealed class HomeListFilter : IAsyncActionFilter
{
    private static readonly Dictionary<(string Controller, string Action), ExclusionSurface> Routes =
        new(new RouteKeyComparer())
        {
            [("Items", "GetResumeItems")] = ExclusionSurface.ContinueWatching,
            [("Items", "GetResumeItemsLegacy")] = ExclusionSurface.ContinueWatching,
            [("TvShows", "GetNextUp")] = ExclusionSurface.NextUp
        };

    private readonly ExclusionStore _store;
    private readonly ILogger<HomeListFilter> _logger;

    public HomeListFilter(ExclusionStore store, ILogger<HomeListFilter> logger)
    {
        _store = store;
        _logger = logger;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!TryGetSurface(context, out ExclusionSurface surface) || IsSingleSeriesNextUp(context, surface))
        {
            await next().ConfigureAwait(false);
            return;
        }

        Guid? userId = CurrentUser.GetId(context.HttpContext.User);
        if (!userId.HasValue)
        {
            await next().ConfigureAwait(false);
            return;
        }

        ExclusionDocument snapshot = await _store.GetSnapshotAsync(userId.Value, context.HttpContext.RequestAborted).ConfigureAwait(false);
        if (!HasExclusions(snapshot, surface))
        {
            await next().ConfigureAwait(false);
            return;
        }

        Page? requestedPage = surface == ExclusionSurface.NextUp
            ? Overfetch(context, snapshot.NextUp.Count)
            : null;

        ActionExecutedContext executed = await next().ConfigureAwait(false);
        if (executed.Exception is not null && !executed.ExceptionHandled)
        {
            return;
        }

        if (executed.Result is not ObjectResult objectResult || objectResult.Value is not QueryResult<BaseItemDto> result)
        {
            _logger.LogWarning("Remove Series could not filter {Controller}/{Action}: unexpected response type {ResponseType}.",
                context.RouteData.Values["controller"],
                context.RouteData.Values["action"],
                executed.Result?.GetType().FullName ?? "null");
            return;
        }

        List<BaseItemDto> kept = result.Items.Where(item => !IsExcluded(item, snapshot, surface)).ToList();
        int removed = result.Items.Count - kept.Count;
        if (requestedPage is not Page page)
        {
            if (removed == 0)
            {
                return;
            }

            objectResult.Value = new QueryResult<BaseItemDto>(
                result.StartIndex,
                Math.Max(0, result.TotalRecordCount - removed),
                kept);
            return;
        }

        IEnumerable<BaseItemDto> window = kept.Skip(page.StartIndex);
        if (page.Limit is int limit)
        {
            window = window.Take(limit);
        }

        // Hidden series beyond the fetched entries are still in Jellyfin's count, so the
        // total can be high by up to the number of hidden series; counting them exactly
        // would mean building every Next Up entry.
        objectResult.Value = new QueryResult<BaseItemDto>(
            page.StartIndex,
            Math.Max(0, result.TotalRecordCount - removed),
            window.ToList());
    }

    internal static bool IsExcluded(BaseItemDto item, ExclusionDocument snapshot, ExclusionSurface surface)
    {
        if (surface == ExclusionSurface.NextUp)
        {
            return item.SeriesId.HasValue && snapshot.NextUp.Contains(item.SeriesId.Value);
        }

        if (snapshot.ContinueWatching.Contains(item.Id) || snapshot.ContinueWatchingEpisodes.Contains(item.Id))
        {
            return true;
        }

        if (snapshot.ContinueWatchingAllowedEpisodes.ContainsKey(item.Id))
        {
            return false;
        }

        return item.SeriesId.HasValue
            && (snapshot.ContinueWatching.Contains(item.SeriesId.Value)
                || snapshot.ContinueWatchingSeries.Contains(item.SeriesId.Value)
                || snapshot.ContinueWatchingSeriesCutoffs.ContainsKey(item.SeriesId.Value));
    }

    // Next Up returns at most one entry per series, so hiding N series can remove at
    // most N entries from any window: asking for N more always leaves a full page.
    // Fetching from 0 lets entries hidden from earlier pages shift later pages too.
    private static Page Overfetch(ActionExecutingContext context, int hiddenSeries)
    {
        int startIndex = context.ActionArguments.TryGetValue("startIndex", out object? startArgument) && startArgument is int requestedStart
            ? requestedStart
            : 0;
        int? limit = context.ActionArguments.TryGetValue("limit", out object? limitArgument) && limitArgument is int requestedLimit
            ? requestedLimit
            : null;

        context.ActionArguments["startIndex"] = 0;
        if (limit.HasValue)
        {
            context.ActionArguments["limit"] = startIndex + limit.Value + hiddenSeries;
        }

        return new Page(startIndex, limit);
    }

    private readonly record struct Page(int StartIndex, int? Limit);

    // A Next Up request for one series comes from that series' own page or from
    // "play next", where hiding the series from the home row should not apply.
    private static bool IsSingleSeriesNextUp(ActionExecutingContext context, ExclusionSurface surface) =>
        surface == ExclusionSurface.NextUp
        && context.ActionArguments.TryGetValue("seriesId", out object? value)
        && value is Guid seriesId
        && seriesId != Guid.Empty;

    private static bool HasExclusions(ExclusionDocument snapshot, ExclusionSurface surface) =>
        surface == ExclusionSurface.NextUp
            ? snapshot.NextUp.Count > 0
            : snapshot.ContinueWatching.Count > 0
                || snapshot.ContinueWatchingEpisodes.Count > 0
                || snapshot.ContinueWatchingSeries.Count > 0
                || snapshot.ContinueWatchingSeriesCutoffs.Count > 0;

    internal static bool TryGetSurface(ActionExecutingContext context, out ExclusionSurface surface)
    {
        surface = default;
        object? controller = context.RouteData.Values.GetValueOrDefault("controller");
        object? action = context.RouteData.Values.GetValueOrDefault("action");
        return controller is string controllerName
            && action is string actionName
            && Routes.TryGetValue((controllerName, actionName), out surface);
    }

    private sealed class RouteKeyComparer : IEqualityComparer<(string Controller, string Action)>
    {
        public bool Equals((string Controller, string Action) x, (string Controller, string Action) y) =>
            StringComparer.OrdinalIgnoreCase.Equals(x.Controller, y.Controller)
            && StringComparer.OrdinalIgnoreCase.Equals(x.Action, y.Action);

        public int GetHashCode((string Controller, string Action) obj) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Controller),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Action));
    }
}
