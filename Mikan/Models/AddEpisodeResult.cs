namespace Mikan.Models
{
    public class AddEpisodeRequest
    {
        public string? EpisodeId { get; set; }
    }

    public enum AddEpisodeStatus
    {
        Success,
        InvalidRequest,
        NotFound,
        UpstreamFailure,
    }

    /// <summary>Result of an add-episode request, shaped for the browser and the HTTP status code.</summary>
    public class AddEpisodeResult
    {
        public bool Success { get; init; }

        public string Message { get; init; } = string.Empty;

        public string? Title { get; init; }

        public AddEpisodeStatus Status { get; init; } = AddEpisodeStatus.Success;

        public static AddEpisodeResult Ok(string title, string message) => new()
        {
            Success = true,
            Status = AddEpisodeStatus.Success,
            Title = title,
            Message = message,
        };

        public static AddEpisodeResult Invalid(string message) => new()
        {
            Status = AddEpisodeStatus.InvalidRequest,
            Message = message,
        };

        public static AddEpisodeResult NotFound(string message) => new()
        {
            Status = AddEpisodeStatus.NotFound,
            Message = message,
        };

        public static AddEpisodeResult Upstream(string message) => new()
        {
            Status = AddEpisodeStatus.UpstreamFailure,
            Message = message,
        };
    }
}
