using Microsoft.Extensions.Logging;
using Mikan.Exceptions;
using Mikan.Models;
using Qbittorrent.Services;
using System.Net;
using System.Text.RegularExpressions;

namespace Mikan.Services
{
    public class MikanService
    {
        private readonly ILogger<MikanService> Logger;
        private readonly MikanBackgroundService MikanBackgroundService;
        private readonly QbittorrentService QbittorrentService;

        public const string MikanSiteUrl = "https://mikanime.tv";
        private static readonly HttpClient HttpClient = new();

        // The episode id ends up in a URL path, so only accept the shape Mikan itself uses.
        private static readonly Regex EpisodeIdRegex = new("^[A-Za-z0-9]{1,32}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex TorrentLinkRegex = new("href=\\\"(.+\\.torrent)\\\"");
        private static readonly Regex EpisodeTitleRegex = new("<p class=\\\"episode-title\\\">(.+)</p>");

        public MikanService(ILogger<MikanService> logger, MikanBackgroundService mikanBackgroundService, QbittorrentService qbittorrentService)
        {
            Logger = logger;
            MikanBackgroundService = mikanBackgroundService;
            QbittorrentService = qbittorrentService;
        }

        public string CreateList()
        {
            return string.Join($"{Environment.NewLine}{Environment.NewLine}", MikanBackgroundService.ListItems());
        }

        public async Task<string> Refresh()
        {
            return await MikanBackgroundService.Refresh();
        }

        public async Task ClearOutDatedCache()
        {
            await MikanBackgroundService.ClearOutDatedCache();
        }

        public async Task ClearCache()
        {
            await MikanBackgroundService.ClearCache();
        }

        public async Task<string> ForceRefresh()
        {
            await MikanBackgroundService.ClearCache();
            return await MikanBackgroundService.Refresh();
        }

        public async Task<string> AddItem(string key)
        {
            if (uint.TryParse(key, out uint receivedKey))
            {
                var foundItem = MikanBackgroundService.AvailableItems.FirstOrDefault(ci => ci.Key == receivedKey);
                if (foundItem != null)
                {
                    await QbittorrentService.AddItem(foundItem.Url);
                    Logger.LogInformation("MIKAN: Added torrent {Title}", foundItem.Title);
                    return $"Added torrent of {foundItem.Title}";

                }
                else
                {
                    Logger.LogInformation("MIKAN: No item match key {Key}", key);
                    throw new ExecutionException($"Unable to find the item by key {key}");
                }
            }
            else
            {
                Logger.LogError("MIKAN: Invalid key {Key}", key);
                throw new ExecutionException("Unable to recognize the key");
            }
        }

        public async Task<AddEpisodeResult> AddEpisodeById(string? episodeId)
        {
            if (string.IsNullOrWhiteSpace(episodeId) || !EpisodeIdRegex.IsMatch(episodeId))
            {
                return AddEpisodeResult.Invalid("Episode ID 不合法。");
            }

            var taskUrl = $"{MikanSiteUrl}/Home/Episode/{episodeId}";

            HttpResponseMessage episodePageResponse;
            string episodePageString;
            try
            {
                episodePageResponse = await HttpClient.GetAsync(taskUrl);
                episodePageString = await episodePageResponse.Content.ReadAsStringAsync();
            }
            catch (Exception exception)
            {
                Logger.LogError(exception, "MIKAN: Unable to fetch the page of episode {EpisodeId}", episodeId);
                return AddEpisodeResult.Upstream("无法连接 Mikan，请稍后再试。");
            }

            if (!episodePageResponse.IsSuccessStatusCode)
            {
                Logger.LogInformation("MIKAN: Episode {EpisodeId} answered {StatusCode}", episodeId, (int)episodePageResponse.StatusCode);
                return AddEpisodeResult.NotFound($"找不到这一集（{episodeId}）。");
            }

            var episodeMatch = TorrentLinkRegex.Match(episodePageString);
            if (!episodeMatch.Success)
            {
                Logger.LogInformation("MIKAN: No torrent link on the page of episode {EpisodeId}", episodeId);
                return AddEpisodeResult.NotFound("这一集没有可下载的种子，可能已经下架。");
            }

            var link = episodeMatch.Groups[1].Value;
            var torrentFinalUrl = link.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? link : MikanSiteUrl + link;

            var episodeNameMatch = EpisodeTitleRegex.Match(episodePageString);
            var episodeName = episodeNameMatch.Success ? WebUtility.HtmlDecode(episodeNameMatch.Groups[1].Value) : $"Episode {episodeId}";

            try
            {
                await QbittorrentService.AddItem(torrentFinalUrl);
            }
            catch (Exception exception)
            {
                Logger.LogError(exception, "MIKAN: qBittorrent rejected {TorrentUrl}", torrentFinalUrl);
                return AddEpisodeResult.Upstream("qBittorrent 没有接受这个种子，请检查客户端状态。");
            }

            Logger.LogInformation("MIKAN: Added torrent url {TorrentUrl} for {EpisodeName}", torrentFinalUrl, episodeName);
            return AddEpisodeResult.Ok(episodeName, $"已添加到 qBittorrent：{episodeName}");
        }
    }
}
