using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Todo.Database;
using Todo.Models;

namespace Todo.Services
{
    /// <summary>
    /// Storage and rules for the todo list. There is no separate "done" flag: completing a date
    /// removes it, and an item with no date left is deleted. That keeps the device, the browser
    /// and the WeCom bot looking at exactly the same data.
    /// </summary>
    public class TodoService
    {
        private readonly TodoContext Context;
        private readonly ILogger<TodoService> Logger;

        public TodoService(TodoContext context, ILogger<TodoService> logger)
        {
            Context = context;
            Logger = logger;
        }

        public async Task<List<TodoItem>> ListAsync()
        {
            var items = await Context.Items.ToListAsync();
            var today = TodoClock.Today();

            return items
                .OrderBy(item => TodoRules.NextDate(item, today) ?? DateOnly.MaxValue)
                .ThenBy(item => item.Name, StringComparer.Ordinal)
                .ToList();
        }

        public Task<TodoItem?> FindAsync(string id) =>
            Context.Items.FirstOrDefaultAsync(item => item.Id == id);

        public async Task<TodoItem> CreateAsync(TodoItem item)
        {
            TodoValidator.Normalize(item);

            var count = await Context.Items.CountAsync();
            if (count >= TodoValidator.MaxItems)
            {
                throw new TodoValidationException($"at most {TodoValidator.MaxItems} items are allowed");
            }

            item.CreatedAt = DateTimeOffset.UtcNow;
            item.UpdatedAt = item.CreatedAt;

            Context.Items.Add(item);
            await Context.SaveChangesAsync();

            Logger.LogInformation("TODO: created {Id} ({Name})", item.Id, item.Name);
            return item;
        }

        public async Task<TodoItem?> UpdateAsync(string id, TodoItem input)
        {
            var item = await FindAsync(id);
            if (item is null)
            {
                return null;
            }

            input.Id = item.Id;
            input.CreatedAt = item.CreatedAt;
            TodoValidator.Normalize(input);

            item.Category = input.Category;
            item.Name = input.Name;
            item.Dates = input.Dates;
            item.Repeat = input.Repeat;
            item.LeadDays = input.LeadDays;
            item.UpdatedAt = DateTimeOffset.UtcNow;

            await Context.SaveChangesAsync();

            Logger.LogInformation("TODO: updated {Id} ({Name})", item.Id, item.Name);
            return item;
        }

        public async Task<bool> DeleteAsync(string id)
        {
            var item = await FindAsync(id);
            if (item is null)
            {
                return false;
            }

            Context.Items.Remove(item);
            await Context.SaveChangesAsync();

            Logger.LogInformation("TODO: deleted {Id} ({Name})", item.Id, item.Name);
            return true;
        }

        public async Task<TodoCompletionResult> CompleteAsync(string id, string? date)
        {
            // The date is part of the request, so reject a malformed one before touching storage.
            var parsed = TodoRules.ParseDate(date);
            if (parsed is null)
            {
                throw new TodoValidationException($"invalid date '{date}', expected {TodoRules.DateFormat}");
            }

            var item = await FindAsync(id);
            if (item is null)
            {
                return TodoCompletionResult.NotFound;
            }

            if (item.Repeat.Count > 0)
            {
                return TodoCompletionResult.Recurring;
            }

            var text = TodoRules.FormatDate(parsed.Value);
            if (!item.Dates.Contains(text))
            {
                return TodoCompletionResult.NotScheduled;
            }

            item.Dates = item.Dates.Where(existing => existing != text).ToList();
            item.UpdatedAt = DateTimeOffset.UtcNow;

            if (item.Dates.Count == 0)
            {
                Context.Items.Remove(item);
                await Context.SaveChangesAsync();

                Logger.LogInformation("TODO: completed last date of {Id} ({Name}), item deleted", item.Id, item.Name);
                return TodoCompletionResult.Deleted;
            }

            await Context.SaveChangesAsync();

            Logger.LogInformation("TODO: completed {Date} of {Id} ({Name})", text, item.Id, item.Name);
            return TodoCompletionResult.Completed;
        }
    }
}
