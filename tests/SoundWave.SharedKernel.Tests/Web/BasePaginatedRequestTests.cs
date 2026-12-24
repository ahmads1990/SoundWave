using FluentAssertions;
using Mapster;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Web.Models;
using SoundWave.SharedKernel.Web.Models.Requests;

namespace SoundWave.SharedKernel.Tests.Web;

/// <summary>
/// Binds real query strings the way list endpoints do.
/// </summary>
public class BasePaginatedRequestTests
{
    #region Public Methods

    /// <summary>
    /// Missing values must use the defaults instead of failing the request, all the way to the query.
    /// </summary>
    [Theory]
    [InlineData("", SharedConstants.Pagination.DefaultPageIndex, SharedConstants.Pagination.DefaultPageSize, SortingDirection.Ascending)]
    [InlineData("?pageSize=50", SharedConstants.Pagination.DefaultPageIndex, 50, SortingDirection.Ascending)]
    [InlineData("?pageIndex=2&pageSize=12&sortDirection=Descending", 2, 12, SortingDirection.Descending)]
    public async Task QueryString_ShouldBindWithDefaults(string queryString, int pageIndex, int pageSize, SortingDirection direction)
    {
        BasePaginatedRequest? bound = null;
        var endpoint = RequestDelegateFactory.Create(([AsParameters] BasePaginatedRequest request) => { bound = request; });
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        context.Request.QueryString = new QueryString(queryString);

        await endpoint.RequestDelegate(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        bound!.Adapt<BasePaginatedQuery>().Should()
            .Be(new BasePaginatedQuery { PageIndex = pageIndex, PageSize = pageSize, SortDirection = direction });
    }

    #endregion
}
