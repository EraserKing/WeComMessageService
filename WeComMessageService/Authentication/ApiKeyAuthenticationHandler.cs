using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using WeComCommon.Models.Configurations;

namespace WeComMessageService.Authentication
{
    /// <summary>
    /// Authenticates machine callers with the shared <c>X-API-Key</c> header.
    ///
    /// Controllers opt in with <c>[Authorize]</c>. The authorization fallback policy makes that the
    /// default, so an endpoint is protected unless it is explicitly marked <c>[AllowAnonymous]</c>:
    /// the WeCom callback authenticates with its own signature, and the Event Grid callback cannot
    /// send a custom header.
    /// </summary>
    public sealed class ApiKeyAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public const string SchemeName = "ApiKey";

        private readonly ApiConfiguration Configuration;

        public ApiKeyAuthenticationHandler(
            IOptionsMonitor<AuthenticationSchemeOptions> options,
            ILoggerFactory logger,
            UrlEncoder encoder,
            IOptions<ApiConfiguration> configuration)
            : base(options, logger, encoder)
        {
            Configuration = configuration.Value;
        }

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var provided = Request.Headers[ApiConfiguration.HeaderName].ToString();
            if (!IsValid(provided))
            {
                return Task.FromResult(AuthenticateResult.Fail("Missing or invalid API key."));
            }

            var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "api-key") }, SchemeName);
            var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }

        protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
        {
            Logger.LogWarning(
                "API: rejected {Method} {Path} from {RemoteIp}",
                Request.Method,
                Request.Path,
                Context.Connection.RemoteIpAddress);

            Response.StatusCode = StatusCodes.Status401Unauthorized;
            Response.ContentType = "application/json; charset=utf-8";
            await Response.WriteAsync("{\"success\":false,\"message\":\"Missing or invalid API key.\"}");
        }

        private bool IsValid(string provided)
        {
            var expected = Configuration.Key;
            if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(provided))
            {
                return false;
            }

            // Constant time: the length is not a secret, the bytes are.
            var expectedBytes = Encoding.UTF8.GetBytes(expected);
            var providedBytes = Encoding.UTF8.GetBytes(provided);
            return CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes);
        }
    }
}
