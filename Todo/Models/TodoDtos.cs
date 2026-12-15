using System.Text.Json.Serialization;

namespace Todo.Models
{
    /// <summary>
    /// Wire shape shared by the REST API, the management page and the e-ink feed. The field names
    /// and the value formats are a contract with the device firmware — do not rename them.
    /// </summary>
    public class TodoItemDto
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("category")]
        public string? Category { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("dates")]
        public List<string>? Dates { get; set; }

        [JsonPropertyName("repeat")]
        public List<string>? Repeat { get; set; }

        [JsonPropertyName("lead_days")]
        public int LeadDays { get; set; }

        /// <summary>Computed for display; ignored on input.</summary>
        [JsonPropertyName("kind")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Kind { get; set; }

        /// <summary>Computed for display; ignored on input.</summary>
        [JsonPropertyName("next_date")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? NextDate { get; set; }
    }

    public class TodoFeedResponse
    {
        [JsonPropertyName("items")]
        public List<TodoItemDto> Items { get; set; } = new();
    }

    public class TodoListResponse
    {
        [JsonPropertyName("items")]
        public List<TodoItemDto> Items { get; set; } = new();
    }

    public class CompleteRequest
    {
        [JsonPropertyName("date")]
        public string? Date { get; set; }
    }

    public class DoneRequest
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("date")]
        public string? Date { get; set; }
    }

    public class ApiError
    {
        [JsonPropertyName("success")]
        public bool Success => false;

        [JsonPropertyName("message")]
        public string Message { get; set; } = string.Empty;

        public ApiError(string message)
        {
            Message = message;
        }
    }
}
