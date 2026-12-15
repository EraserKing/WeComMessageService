using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Todo.Models;
using Todo.Services;

namespace Todo.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class TodoController : ControllerBase
    {
        private readonly TodoService TodoService;

        public TodoController(TodoService todoService)
        {
            TodoService = todoService;
        }

        /// <summary>All items, nearest date first.</summary>
        [HttpGet]
        public async Task<ActionResult<TodoListResponse>> List()
        {
            var today = TodoClock.Today();
            var items = await TodoService.ListAsync();
            return Ok(new TodoListResponse
            {
                Items = items.Select(item => TodoMapper.ToDto(item, today)).ToList(),
            });
        }

        [HttpGet("{id}")]
        public async Task<ActionResult<TodoItemDto>> Get(string id)
        {
            var item = await TodoService.FindAsync(id);
            return item is null ? NotFound(new ApiError("item not found")) : Ok(TodoMapper.ToDto(item, TodoClock.Today()));
        }

        [HttpPost]
        public async Task<ActionResult<TodoItemDto>> Create([FromBody] TodoItemDto request)
        {
            var item = await TodoService.CreateAsync(TodoMapper.FromDto(request));
            var dto = TodoMapper.ToDto(item, TodoClock.Today());
            return CreatedAtAction(nameof(Get), new { id = item.Id }, dto);
        }

        [HttpPut("{id}")]
        public async Task<ActionResult<TodoItemDto>> Update(string id, [FromBody] TodoItemDto request)
        {
            var item = await TodoService.UpdateAsync(id, TodoMapper.FromDto(request));
            return item is null
                ? NotFound(new ApiError("item not found"))
                : Ok(TodoMapper.ToDto(item, TodoClock.Today()));
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(string id)
        {
            return await TodoService.DeleteAsync(id)
                ? NoContent()
                : NotFound(new ApiError("item not found"));
        }

        /// <summary>Complete one date of an item. The date disappears; the last one deletes the item.</summary>
        [HttpPost("{id}/complete")]
        public async Task<IActionResult> Complete(string id, [FromBody] CompleteRequest request)
        {
            return ToActionResult(await TodoService.CompleteAsync(id, request.Date));
        }

        /// <summary>
        /// Same operation in the shape the e-ink device sends. Kept as its own route because the
        /// firmware has no concept of REST paths.
        /// </summary>
        [HttpPost("/api/done")]
        public async Task<IActionResult> Done([FromBody] DoneRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Id))
            {
                return BadRequest(new ApiError("id is required"));
            }

            if (string.IsNullOrWhiteSpace(request.Date))
            {
                return BadRequest(new ApiError("date is required"));
            }

            return ToActionResult(await TodoService.CompleteAsync(request.Id, request.Date));
        }

        /// <summary>Compact feed consumed by the e-ink device. Do not change the wire shape.</summary>
        [HttpGet("/api/todo.json")]
        public async Task<ActionResult<TodoFeedResponse>> Feed()
        {
            var today = TodoClock.Today();
            var items = await TodoService.ListAsync();
            return Ok(new TodoFeedResponse
            {
                Items = items.Select(item => TodoMapper.ToDto(item, today)).ToList(),
            });
        }

        private ActionResult ToActionResult(TodoCompletionResult result)
        {
            return result switch
            {
                TodoCompletionResult.Completed => Ok(new { success = true, message = "completed" }),
                TodoCompletionResult.Deleted => Ok(new { success = true, message = "completed, item deleted" }),
                TodoCompletionResult.NotFound => NotFound(new ApiError("item not found")),
                TodoCompletionResult.Recurring => Conflict(new ApiError("recurring items cannot be completed")),
                _ => Conflict(new ApiError("the item is not scheduled for that date")),
            };
        }
    }
}
