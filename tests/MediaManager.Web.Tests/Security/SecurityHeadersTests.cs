using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using MediaManager.Web.Endpoints;
using MediaManager.Web.Security;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Security;

/// <summary>
/// Güvenlik başlıkları ve CSP (İB 5.8; CLAUDE.md §2A; Risks.md S5, S9, S10), sertifika indirme ve durum değiştiren API'lerin
/// <c>X-MM-Request</c> başlığı.
/// </summary>
public sealed partial class SecurityHeadersTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/")]
    [InlineData("/account/login")]
    [InlineData("/api/olmayan")]
    [InlineData("/olmayan-sayfa")]
    public async Task Every_response_carries_the_security_headers(string url)
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());

        using var response = await client.SendAsync(Request(url), Ct);

        Assert.Equal(SecurityHeadersMiddleware.ContentSecurityPolicy, Single(response, "Content-Security-Policy"));
        Assert.Equal("nosniff", Single(response, "X-Content-Type-Options"));
        Assert.Equal("DENY", Single(response, "X-Frame-Options"));
        Assert.Equal("no-referrer", Single(response, "Referrer-Policy"));
        Assert.Equal("same-origin", Single(response, "Cross-Origin-Opener-Policy"));
        Assert.Contains("camera=()", Single(response, "Permissions-Policy"), StringComparison.Ordinal);
        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
    }

    [Fact]
    public async Task Static_assets_also_carry_the_policy()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var css = CssLink().Match(await client.GetStringAsync("/", Ct)).Groups["href"].Value;

        using var response = await client.GetAsync("/" + css, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", Single(response, "X-Content-Type-Options"));
        Assert.Equal(SecurityHeadersMiddleware.ContentSecurityPolicy, Single(response, "Content-Security-Policy"));
    }

    [Fact]
    public void Policy_allows_only_the_server_itself()
    {
        var policy = SecurityHeadersMiddleware.ContentSecurityPolicy;

        Assert.DoesNotContain("http", policy, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("unsafe", policy, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("*", policy, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", policy, StringComparison.Ordinal);
        Assert.Contains("object-src 'none'", policy, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/libraries")]
    [InlineData("/admin/users")]
    [InlineData("/admin/users/new")]
    [InlineData("/account/sessions")]
    [InlineData("/account/two-factor")]
    public async Task Pages_have_no_inline_scripts_or_style_attributes(string url)
    {
        using var factory = new MediaManagerWebFactory();
        await factory.CreateLibraryAsync("Filmler", @"D:\Filmler");
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync(url, Ct);

        Assert.DoesNotMatch(InlineScript(), html);
        Assert.DoesNotContain(" style=", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(EventHandlerAttribute(), html);
    }

    [Fact]
    public async Task Login_page_has_no_inline_scripts_or_style_attributes()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        using var request = Request("/account/login");
        request.Headers.Add(MediaManagerWebFactory.AnonymousHeader, "1");

        var html = await (await client.SendAsync(request, Ct)).Content.ReadAsStringAsync(Ct);

        Assert.DoesNotMatch(InlineScript(), html);
        Assert.DoesNotContain(" style=", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Authority_certificate_is_public_and_contains_no_private_key()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        using var request = Request(CertificateEndpoints.Route);
        request.Headers.Add(MediaManagerWebFactory.AnonymousHeader, "1");

        using var response = await client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(CertificateEndpoints.ContentType, response.Content.Headers.ContentType?.MediaType);
        Assert.EndsWith("-ca.cer", response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName, StringComparison.Ordinal);
        using var certificate = X509CertificateLoader.LoadCertificate(await response.Content.ReadAsByteArrayAsync(Ct));
        Assert.False(certificate.HasPrivateKey);
        Assert.True(certificate.Extensions.OfType<X509BasicConstraintsExtension>().Single().CertificateAuthority);
    }

    [Fact]
    public void Every_state_changing_api_requires_the_client_header()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        var unsafeMethods = new[] { "POST", "PUT", "PATCH", "DELETE" };
        var apiEndpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText!.StartsWith("/api/", StringComparison.Ordinal))
            .Where(endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Any(unsafeMethods.Contains) == true)
            .ToList();

        Assert.NotEmpty(apiEndpoints);
        Assert.All(apiEndpoints, endpoint =>
            Assert.True(endpoint.Metadata.GetMetadata<ClientRequestHeader.Marker>() is not null, $"{endpoint.RoutePattern.RawText} X-MM-Request istemiyor"));
    }

    private static HttpRequestMessage Request(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("text/html");
        return request;
    }

    private static string Single(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) || response.Content.Headers.TryGetValues(name, out values)
            ? Assert.Single(values)
            : throw new Xunit.Sdk.XunitException($"{name} başlığı yok");

    [GeneratedRegex("<script(?![^>]*\\bsrc=)[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex InlineScript();

    [GeneratedRegex("\\son[a-z]+=\"", RegexOptions.IgnoreCase)]
    private static partial Regex EventHandlerAttribute();

    [GeneratedRegex("href=\"(?<href>css/app[^\"]*\\.css)\"")]
    private static partial Regex CssLink();
}
