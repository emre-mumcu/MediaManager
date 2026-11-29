using System.Net;
using System.Text.RegularExpressions;

namespace MediaManager.Web.Tests.Infrastructure;

/// <summary>Static SSR formlarını gerçek tarayıcı gibi gönderir: antiforgery token'ı sayfadan okur.</summary>
internal static partial class HtmlForms
{
    /// <summary>Sayfayı açar, formun antiforgery token'ını alır ve alanlarla birlikte gönderir.</summary>
    public static async Task<HttpResponseMessage> SubmitAsync(
        HttpClient client,
        string pageUrl,
        string formName,
        IReadOnlyDictionary<string, string> fields,
        CancellationToken cancellationToken)
    {
        var page = await client.GetStringAsync(pageUrl, cancellationToken);
        var token = AntiforgeryToken().Match(page);
        if (!token.Success)
        {
            throw new InvalidOperationException("Sayfada antiforgery token bulunamadı.");
        }

        var values = new Dictionary<string, string>(fields)
        {
            ["_handler"] = formName,
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token.Groups["value"].Value),
        };

        using var content = new FormUrlEncodedContent(values);
        return await client.PostAsync(pageUrl, content, cancellationToken);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" value=\"(?<value>[^\"]+)\"")]
    private static partial Regex AntiforgeryToken();
}
