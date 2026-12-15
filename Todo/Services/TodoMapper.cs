using Todo.Models;

namespace Todo.Services
{
    public static class TodoMapper
    {
        public static TodoItemDto ToDto(TodoItem item, DateOnly today) => new()
        {
            Id = item.Id,
            Category = item.Category,
            Name = item.Name,
            Dates = item.Dates,
            Repeat = item.Repeat,
            LeadDays = item.LeadDays,
            Kind = TodoRules.KindOf(item) switch
            {
                TodoKind.Once => "once",
                TodoKind.Several => "several",
                _ => "recurring",
            },
            NextDate = TodoRules.NextDate(item, today) is { } next ? TodoRules.FormatDate(next) : null,
        };

        public static TodoItem FromDto(TodoItemDto dto) => new()
        {
            Id = string.IsNullOrWhiteSpace(dto.Id) ? Guid.NewGuid().ToString("N") : dto.Id.Trim(),
            Category = dto.Category ?? string.Empty,
            Name = dto.Name ?? string.Empty,
            Dates = dto.Dates?.ToList() ?? new List<string>(),
            Repeat = dto.Repeat?.ToList() ?? new List<string>(),
            LeadDays = dto.LeadDays,
        };
    }
}
