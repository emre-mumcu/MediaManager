using System.Net;
using MediaManager.Web.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaManager.Web.Tests.Security;

public sealed class LocalNetworkOnlyMiddlewareTests
{
    [Fact]
    public async Task Local_request_reaches_the_next_middleware()
    {
        var (context, nextCalled) = await InvokeFrom("192.168.1.20");

        Assert.True(nextCalled);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task Internet_request_is_rejected_with_403()
    {
        var (context, nextCalled) = await InvokeFrom("203.0.113.9");

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    private static async Task<(HttpContext Context, bool NextCalled)> InvokeFrom(string remoteAddress)
    {
        var nextCalled = false;
        var middleware = new LocalNetworkOnlyMiddleware(
            _ => { nextCalled = true; return Task.CompletedTask; },
            new LocalNetworkPolicy(() => []),
            NullLogger<LocalNetworkOnlyMiddleware>.Instance);

        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(remoteAddress);

        await middleware.InvokeAsync(context);
        return (context, nextCalled);
    }
}
