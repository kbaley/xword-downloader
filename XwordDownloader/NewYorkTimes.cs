using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace XwordDownloader;

public class NewYorkTimes(ILogger<NewYorkTimes>? logger = null)
{
    private const string DailyPuzzleUrl = "https://www.nytimes.com/svc/crosswords/v6/puzzle/daily";

    /// <summary>
    /// Download the New York Times crossword puzzles for the last specified number of days.
    ///
    /// This requires a NYTS_COOKIE environment variable to be set with the NYT-S cookie value.
    /// I.e. you need a subscription
    /// </summary>
    public async Task<DownloadResult> DownloadPuzzle(int numberOfDays = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(numberOfDays);

        var nytsCookie = Environment.GetEnvironmentVariable("NYTS_COOKIE") ?? "";
        if (string.IsNullOrEmpty(nytsCookie))
        {
            throw new Exception("NYTS_COOKIE environment variable not found.");
        }
        var cookies = "NYT-S=" + nytsCookie;

        using var httpClient = new HttpClient(new CookiePresenceLoggingHandler(logger));

        var latest = await GetPuzzle(httpClient, $"{DailyPuzzleUrl}.json", cookies);
        var puzzles = new List<(int Id, DateOnly PublicationDate)> { latest };
        for (var daysBack = 1; daysBack < numberOfDays; daysBack++)
        {
            var date = latest.PublicationDate.AddDays(-daysBack).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            puzzles.Add(await GetPuzzle(httpClient, $"{DailyPuzzleUrl}/{date}.json", cookies));
        }
        puzzles.Reverse();

        foreach (var puzzle in puzzles)
        {
            // Default to left-handed. If you're right-handed, I'll take a pull request but I don't expect
            // anyone else to use this but me so it's hard-coded
            var printOption = "southpaw=true";
            var puzzleUrl = $"https://www.nytimes.com/svc/crosswords/v2/puzzle/{puzzle.Id}.pdf?{printOption}";
            Console.WriteLine(puzzleUrl);

            using var request = CreateRequest(puzzleUrl, cookies);
            using var response = await httpClient.SendAsync(request);
            var fallbackName = (puzzle.Id, puzzle.PublicationDate.DayOfWeek == DayOfWeek.Sunday);
            await PdfDownloader.DownloadPdf($"{fallbackName}.pdf", response);
        }

        return DownloadResult.Succeeded($"Downloaded {puzzles.Count} puzzle(s).");
    }

    private static HttpRequestMessage CreateRequest(string url, string cookies)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("Cookie", cookies);
        request.Headers.UserAgent.ParseAdd("xword-downloader/1.0");
        return request;
    }

    private static async Task<(int Id, DateOnly PublicationDate)> GetPuzzle(HttpClient client, string url, string cookies)
    {
        using var request = CreateRequest(url, cookies);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();

        using var body = await response.Content.ReadAsStreamAsync();
        using var json = await JsonDocument.ParseAsync(body);
        var puzzle = json.RootElement;
        return (
            puzzle.GetProperty("id").GetInt32(),
            DateOnly.ParseExact(puzzle.GetProperty("publicationDate").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture));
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
