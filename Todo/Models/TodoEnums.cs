namespace Todo.Models
{
    public enum TodoKind
    {
        /// <summary>One date.</summary>
        Once,

        /// <summary>Several independent dates.</summary>
        Several,

        /// <summary>One to four recurrence rules; cannot be completed.</summary>
        Recurring,
    }

    public enum TodoCompletionResult
    {
        Completed,

        /// <summary>The last date was removed, so the item is gone.</summary>
        Deleted,

        NotFound,

        /// <summary>Recurring items are templates and never complete.</summary>
        Recurring,

        /// <summary>The item exists but has no such date.</summary>
        NotScheduled,
    }

    public class TodoValidationException : Exception
    {
        public TodoValidationException(string message) : base(message)
        {
        }
    }
}
