namespace Todo.Models
{
    /// <summary>
    /// One todo entry. An item is exactly one of three kinds, decided by which collection is
    /// non-empty:
    ///
    /// <list type="bullet">
    /// <item><c>Dates</c> with one entry — happens once;</item>
    /// <item><c>Dates</c> with several entries — independent occurrences of the same task;</item>
    /// <item><c>Repeat</c> with one to four rules — a recurring template.</item>
    /// </list>
    ///
    /// The two collections are mutually exclusive. Recurring items are templates and can never be
    /// completed; completing a one-off or several item removes that date and deletes the item when
    /// no date is left.
    /// </summary>
    public class TodoItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");

        public string Category { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        /// <summary>Dates in <c>yyyy-MM-dd</c> form, sorted ascending.</summary>
        public List<string> Dates { get; set; } = new();

        /// <summary>Rules such as <c>weekly:tue</c>, <c>monthly:15</c>, <c>yearly:11-02</c>.</summary>
        public List<string> Repeat { get; set; } = new();

        public int LeadDays { get; set; }

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
