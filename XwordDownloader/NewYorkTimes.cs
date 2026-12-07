using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace XwordDownloader;

public class NewYorkTimes(ILogger<NewYorkTimes>? logger = null)
{
    /// <summary>
    /// Download the New York Times crossword puzzles for the last specified number of days.
    ///
    /// This requires a NYTS_COOKIE environment variable to be set with the NYT-S cookie value.
    /// I.e. you need a subscription
    /// </summary>
    public async Task<DownloadResult> DownloadPuzzle(int numberOfDays = 1)
    {
        var nytsCookie = Environment.GetEnvironmentVariable("NYTS_COOKIE") ?? "";
        if (string.IsNullOrEmpty(nytsCookie))
        {
            throw new Exception("NYTS_COOKIE environment variable not found.");
        }
        var cookies = "NYT-S=" + nytsCookie;

        using var httpClient = new HttpClient(new CookiePresenceLoggingHandler(logger));

        var requestUrl = $"https://www.nytimes.com/svc/crosswords/v3/36569100/puzzles.json?publish_type=daily&sort_order=asc&sort_by=print_date&limit={numberOfDays}";
        using var puzzleListRequest = CreateRequest(requestUrl, cookies);
        using var puzzleListResponse = await httpClient.SendAsync(puzzleListRequest);
        puzzleListResponse.EnsureSuccessStatusCode();

        var jsonResponse = await puzzleListResponse.Content.ReadAsStringAsync();
        var puzzleIds = ParsePuzzleIds(jsonResponse);

        foreach (var puzzleId in puzzleIds)
        {
            // Default to left-handed. If you're right-handed, I'll take a pull request but I don't expect
            // anyone else to use this but me so it's hard-coded
            var printOption = "southpaw=true";
            var puzzleUrl = $"https://www.nytimes.com/svc/crosswords/v2/puzzle/{puzzleId.PuzzleId}.pdf?{printOption}";
            Console.WriteLine(puzzleUrl);

            using var request = CreateRequest(puzzleUrl, cookies);
            using var response = await httpClient.SendAsync(request);
            await PdfDownloader.DownloadPdf($"{puzzleId}.pdf", response);
        }

        return DownloadResult.Succeeded($"Downloaded {puzzleIds.Count} puzzle(s).");
    }

    private static HttpRequestMessage CreateRequest(string url, string cookies)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("Cookie", cookies);
        request.Headers.UserAgent.ParseAdd("xword-downloader/1.0");
        return request;
    }

    private static List<(int PuzzleId, bool IsSunday)> ParsePuzzleIds(string jsonResponse)
    {
        var puzzleIds = new List<(int, bool)>();
        var jsonDoc = JsonDocument.Parse(jsonResponse);
        foreach (var result in jsonDoc.RootElement.GetProperty("results").EnumerateArray())
        {
            var puzzleId = result.GetProperty("puzzle_id").GetInt32();
            var printDate = result.GetProperty("print_date").GetDateTime();
            var isSunday = printDate.DayOfWeek == DayOfWeek.Sunday;
            puzzleIds.Add((puzzleId, isSunday));
        }
        return puzzleIds;
    }

    private sealed class CookiePresenceLoggingHandler(ILogger<NewYorkTimes>? logger)
        : DelegatingHandler(new HttpClientHandler())
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var hasNytCookie = request.Headers.TryGetValues("Cookie", out var headers) &&
                headers.Any(header => header.Split(';').Any(cookie =>
                    cookie.TrimStart().StartsWith("NYT-S=", StringComparison.Ordinal)));

            logger?.LogInformation(
                "Outgoing NYT request to {RequestPath}. NYT-S cookie present: {NytCookiePresent}. User-Agent: {UserAgent}.",
                request.RequestUri?.AbsolutePath,
                hasNytCookie,
                request.Headers.UserAgent.ToString());

            return base.SendAsync(request, cancellationToken);
        }
    }
}
