using MediaManager.Web.Logging;
using Microsoft.AspNetCore.Http;

namespace MediaManager.Web.Tests.Logging;

public sealed class CorrelationIdMiddlewareTests
{
    [Fact]
    public async Task Generates_identifier_when_request_has_none()
    {
        var context = new DefaultHttpContext();

        await new CorrelationIdMiddleware(_ => Task.CompletedTask).InvokeAsync(context);

        var id = context.Response.Headers[CorrelationIdMiddleware.HeaderName].ToString();
        Assert.Equal(32, id.Length);
        Assert.Equal(id, context.TraceIdentifier);
    }

    [Fact]
    public async Task Accepts_well_formed_identifier_from_client()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[CorrelationIdMiddleware.HeaderName] = "abc-123-DEF";

        await new CorrelationIdMiddleware(_ => Task.CompletedTask).InvokeAsync(context);

        Assert.Equal("abc-123-DEF", context.Response.Headers[CorrelationIdMiddleware.HeaderName].ToString());
    }

    [Theory]
    [InlineData("satır\r\nsahte-log")]
    [InlineData("<script>")]
    [InlineData("boşluk var")]
    [InlineData("ı-türkçe")]
    public async Task Replaces_malformed_identifier(string malformed)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[CorrelationIdMiddleware.HeaderName] = malformed;

        await new CorrelationIdMiddleware(_ => Task.CompletedTask).InvokeAsync(context);

        var id = context.Response.Headers[CorrelationIdMiddleware.HeaderName].ToString();
        Assert.NotEqual(malformed, id);
        Assert.Equal(32, id.Length);
    }

    [Fact]
    public void Rejects_identifier_longer_than_limit()
    {
        var tooLong = new string('a', CorrelationIdMiddleware.MaxLength + 1);

        Assert.Null(CorrelationIdMiddleware.AcceptOrNull(tooLong));
        Assert.NotNull(CorrelationIdMiddleware.AcceptOrNull(tooLong[..^1]));
    }
}
