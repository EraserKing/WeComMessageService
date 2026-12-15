using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Mikan.Models;
using Mikan.Services;

namespace Mikan.Controllers
{
    // This is not working when added as an application part in the main project
    // Manually add route controller in endpoint for each method
    [Authorize]
    [Route("api/[controller]")]
    [ApiController]
    public class MikanController : ControllerBase
    {
        private readonly MikanService MikanService;

        public MikanController(MikanService mikanService)
        {
            this.MikanService = mikanService;
        }

        /// <summary>
        /// Adds one episode to qBittorrent. Called by the management page after the user taps a
        /// notification, so the response says what happened in words the page can show as-is.
        /// </summary>
        [HttpPost("addEpisode")]
        public async Task<IActionResult> AddEpisode([FromBody] AddEpisodeRequest request)
        {
            var result = await MikanService.AddEpisodeById(request?.EpisodeId);

            return result.Status switch
            {
                AddEpisodeStatus.Success => Ok(result),
                AddEpisodeStatus.InvalidRequest => BadRequest(result),
                AddEpisodeStatus.NotFound => NotFound(result),
                _ => StatusCode(StatusCodes.Status502BadGateway, result),
            };
        }
    }
}
