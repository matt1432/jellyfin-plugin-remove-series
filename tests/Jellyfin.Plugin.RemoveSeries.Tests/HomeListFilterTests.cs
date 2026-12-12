using System.Security.Claims;
using Jellyfin.Plugin.RemoveSeries.Models;
using Jellyfin.Plugin.RemoveSeries.Services;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Querying;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jellyfin.Plugin.RemoveSeries.Tests;

public sealed class HomeListFilterTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"remove-series-filter-tests-{Guid.NewGuid():N}");

    [Fact]
    public async Task SeriesExclusionHidesOldResumeEpisodesButKeepsReactivatedEpisode()
    {
        Guid userId = Guid.NewGuid();
        Guid hiddenSeries = Guid.NewGuid();
        Guid visibleSeries = Guid.NewGuid();
        ExclusionStore store = new(_directory, NullLogger<ExclusionStore>.Instance);
        Guid oldEpisode = Guid.NewGuid();
        Guid reactivatedEpisode = Guid.NewGuid();
        await store.AddContinueWatchingSeriesAsync(userId, hiddenSeries);
        await store.ReactivateAfterPlaybackStartAsync(userId, reactivatedEpisode, hiddenSeries);
        HomeListFilter filter = new(store, NullLogger<HomeListFilter>.Instance);
        QueryResult<BaseItemDto> queryResult = new(
            0,
            3,
            [
                new BaseItemDto { Id = oldEpisode, SeriesId = hiddenSeries },
                new BaseItemDto { Id = reactivatedEpisode, SeriesId = hiddenSeries },
                new BaseItemDto { Id = Guid.NewGuid(), SeriesId = visibleSeries }
            ]);
        (ActionExecutingContext executing, ActionExecutedContext executed) = CreateContexts(userId, "Items", "GetResumeItems", queryResult);

        await filter.OnActionExecutionAsync(executing, () => Task.FromResult(executed));

        QueryResult<BaseItemDto> filtered = Assert.IsType<QueryResult<BaseItemDto>>(Assert.IsType<ObjectResult>(executed.Result).Value);
        Assert.Equal(2, filtered.Items.Count);
        Assert.Contains(filtered.Items, item => item.SeriesId == hiddenSeries);
        Assert.Contains(filtered.Items, item => item.SeriesId == visibleSeries);
        Assert.Equal(2, filtered.TotalRecordCount);
    }

    [Fact]
    public async Task EpisodeExclusionHidesOnlyThatResumeEpisode()
    {
        Guid userId = Guid.NewGuid();
        Guid seriesId = Guid.NewGuid();
        Guid hiddenEpisode = Guid.NewGuid();
        Guid visibleEpisode = Guid.NewGuid();
        ExclusionStore store = new(_directory, NullLogger<ExclusionStore>.Instance);
        await store.AddContinueWatchingEpisodeAsync(userId, hiddenEpisode);
        HomeListFilter filter = new(store, NullLogger<HomeListFilter>.Instance);
        QueryResult<BaseItemDto> queryResult = new(0, 2,
        [
            new BaseItemDto { Id = hiddenEpisode, SeriesId = seriesId },
            new BaseItemDto { Id = visibleEpisode, SeriesId = seriesId }
        ]);
        (ActionExecutingContext executing, ActionExecutedContext executed) = CreateContexts(userId, "Items", "GetResumeItems", queryResult);

        await filter.OnActionExecutionAsync(executing, () => Task.FromResult(executed));

        QueryResult<BaseItemDto> filtered = Assert.IsType<QueryResult<BaseItemDto>>(Assert.IsType<ObjectResult>(executed.Result).Value);
        Assert.Single(filtered.Items);
        Assert.Equal(visibleEpisode, filtered.Items[0].Id);
    }

    [Fact]
    public async Task KeepsResumeResultsWhenSeriesIsExcludedOnlyFromNextUp()
    {
        Guid userId = Guid.NewGuid();
        Guid seriesId = Guid.NewGuid();
        ExclusionStore store = new(_directory, NullLogger<ExclusionStore>.Instance);
        await store.AddNextUpSeriesAsync(userId, seriesId);
        HomeListFilter filter = new(store, NullLogger<HomeListFilter>.Instance);
        QueryResult<BaseItemDto> queryResult = new(0, 1, [new BaseItemDto { Id = Guid.NewGuid(), SeriesId = seriesId }]);
        (ActionExecutingContext executing, ActionExecutedContext executed) = CreateContexts(userId, "Items", "GetResumeItems", queryResult);

        await filter.OnActionExecutionAsync(executing, () => Task.FromResult(executed));

        QueryResult<BaseItemDto> filtered = Assert.IsType<QueryResult<BaseItemDto>>(Assert.IsType<ObjectResult>(executed.Result).Value);
        Assert.Single(filtered.Items);
    }

    [Fact]
    public async Task NextUpRowStaysFullWhenHiddenSeriesFallInsideTheRequestedPage()
    {
        Guid userId = Guid.NewGuid();
        Guid[] series = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        ExclusionStore store = new(_directory, NullLogger<ExclusionStore>.Instance);
        await store.AddNextUpSeriesAsync(userId, series[0]);
        await store.AddNextUpSeriesAsync(userId, series[2]);
        HomeListFilter filter = new(store, NullLogger<HomeListFilter>.Instance);

        QueryResult<BaseItemDto> row = await RunNextUpAsync(filter, userId, series, new() { ["limit"] = 3 });

        Assert.Equal([series[1], series[3], series[4]], row.Items.Select(item => item.SeriesId!.Value));
    }

    [Fact]
    public async Task NextUpRowNeverExceedsRequestedLimitWhenHiddenSeriesAreOutsideThePage()
    {
        Guid userId = Guid.NewGuid();
        Guid[] series = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        ExclusionStore store = new(_directory, NullLogger<ExclusionStore>.Instance);
        await store.AddNextUpSeriesAsync(userId, series[4]);
        HomeListFilter filter = new(store, NullLogger<HomeListFilter>.Instance);

        QueryResult<BaseItemDto> row = await RunNextUpAsync(filter, userId, series, new() { ["limit"] = 2 });

        Assert.Equal([series[0], series[1]], row.Items.Select(item => item.SeriesId!.Value));
    }

    [Fact]
    public async Task NextUpPagesContinueWhereTheFilteredPreviousPageStopped()
    {
        Guid userId = Guid.NewGuid();
        Guid[] series = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        ExclusionStore store = new(_directory, NullLogger<ExclusionStore>.Instance);
        await store.AddNextUpSeriesAsync(userId, series[1]);
        HomeListFilter filter = new(store, NullLogger<HomeListFilter>.Instance);

        QueryResult<BaseItemDto> firstPage = await RunNextUpAsync(filter, userId, series, new() { ["startIndex"] = 0, ["limit"] = 2 });
        QueryResult<BaseItemDto> secondPage = await RunNextUpAsync(filter, userId, series, new() { ["startIndex"] = 2, ["limit"] = 2 });

        Assert.Equal([series[0], series[2]], firstPage.Items.Select(item => item.SeriesId!.Value));
        Assert.Equal([series[3], series[4]], secondPage.Items.Select(item => item.SeriesId!.Value));
        Assert.Equal(2, secondPage.StartIndex);
        Assert.Equal(5, secondPage.TotalRecordCount);
    }

    [Fact]
    public async Task HiddenSeriesKeepsItsNextEpisodeOnItsOwnPage()
    {
        Guid userId = Guid.NewGuid();
        Guid hiddenSeries = Guid.NewGuid();
        ExclusionStore store = new(_directory, NullLogger<ExclusionStore>.Instance);
        await store.AddNextUpSeriesAsync(userId, hiddenSeries);
        HomeListFilter filter = new(store, NullLogger<HomeListFilter>.Instance);

        QueryResult<BaseItemDto> row = await RunNextUpAsync(
            filter,
            userId,
            [Guid.NewGuid(), hiddenSeries],
            new() { ["seriesId"] = (Guid?)hiddenSeries, ["limit"] = 1 });

        Assert.Equal(hiddenSeries, Assert.Single(row.Items).SeriesId);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    // Stands in for Jellyfin's TvShows/GetNextUp: one entry per series, most recently
    // watched first, paged by the bound startIndex/limit arguments after the full
    // count is taken.
    private static async Task<QueryResult<BaseItemDto>> RunNextUpAsync(
        HomeListFilter filter,
        Guid userId,
        IReadOnlyList<Guid> seriesByLastWatched,
        Dictionary<string, object?> arguments)
    {
        (ActionExecutingContext executing, ActionExecutedContext executed) = CreateContexts(
            userId,
            "TvShows",
            "GetNextUp",
            new QueryResult<BaseItemDto>(),
            arguments);

        await filter.OnActionExecutionAsync(executing, () =>
        {
            int startIndex = Argument(executing, "startIndex") as int? ?? 0;
            int? limit = Argument(executing, "limit") as int?;
            Guid? seriesId = Argument(executing, "seriesId") as Guid?;
            List<BaseItemDto> all = seriesByLastWatched
                .Where(id => seriesId is null || id == seriesId)
                .Select(id => new BaseItemDto { Id = Guid.NewGuid(), SeriesId = id })
                .ToList();
            IEnumerable<BaseItemDto> page = all.Skip(startIndex);
            if (limit.HasValue)
            {
                page = page.Take(limit.Value);
            }

            executed.Result = new ObjectResult(new QueryResult<BaseItemDto>(startIndex, all.Count, page.ToList()));
            return Task.FromResult(executed);
        });

        return Assert.IsType<QueryResult<BaseItemDto>>(Assert.IsType<ObjectResult>(executed.Result).Value);
    }

    private static object? Argument(ActionExecutingContext context, string name) =>
        context.ActionArguments.TryGetValue(name, out object? value) ? value : null;

    private static (ActionExecutingContext Executing, ActionExecutedContext Executed) CreateContexts(
        Guid userId,
        string controller,
        string action,
        QueryResult<BaseItemDto> result,
        Dictionary<string, object?>? arguments = null)
    {
        DefaultHttpContext httpContext = new()
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("Jellyfin-UserId", userId.ToString())], "test"))
        };
        RouteData routeData = new();
        routeData.Values["controller"] = controller;
        routeData.Values["action"] = action;
        ActionContext actionContext = new(httpContext, routeData, new ActionDescriptor());
        List<IFilterMetadata> filters = [];
        object controllerInstance = new();
        ActionExecutingContext executing = new(actionContext, filters, arguments ?? [], controllerInstance);
        ActionExecutedContext executed = new(actionContext, filters, controllerInstance)
        {
            Result = new ObjectResult(result)
        };
        return (executing, executed);
    }
}
