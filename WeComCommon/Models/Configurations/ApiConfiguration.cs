namespace WeComCommon.Models.Configurations
{
    /// <summary>
    /// Shared secret for callers that are not WeCom itself: the e-ink device, the management
    /// pages and any script that drives the HTTP API. The value is static, comes from
    /// configuration and is rotated by changing it and restarting the service.
    /// </summary>
    public class ApiConfiguration
    {
        public const string HeaderName = "X-API-Key";

        public string Key { get; set; } = string.Empty;
    }
}
