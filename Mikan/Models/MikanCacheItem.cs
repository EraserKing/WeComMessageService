namespace Mikan.Models
{
    public class MikanCacheItem
    {
        public DateTime ReceivedDateTime { get; set; }
        public string Title { get; set; }
        public string Url { get; set; }
        public int Key { get; set; }
        public string EpisodeId { get; set; }

        /// <summary>
        /// One line of a WeCom notification: the title, then the management page that adds the
        /// episode when opened. The key travels in the link so the page can act on its own.
        /// </summary>
        public string MakeCardContent(string publicHost, string apiKey)
        {
            if (string.IsNullOrEmpty(EpisodeId) || string.IsNullOrEmpty(publicHost))
            {
                return $"{Key}: {Title}";
            }

            var url = $"{publicHost.TrimEnd('/')}/pages/mikan/?episodeId={Uri.EscapeDataString(EpisodeId)}";
            if (!string.IsNullOrEmpty(apiKey))
            {
                url += $"&key={Uri.EscapeDataString(apiKey)}";
            }

            return $"{Key}: {Title}{Environment.NewLine}{url}";
        }
    }
}
