using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Todo.Models;

namespace Todo.Services
{
    /// <summary>
    /// Server side validation. The limits are the ones the e-ink firmware can represent, so a
    /// document that validates here always renders on the device.
    /// </summary>
    public static class TodoValidator
    {
        public const int MaxItems = 24;
        public const int MaxDates = 16;
        public const int MaxRepeats = 4;
        public const int MaxNameBytes = 64;
        public const int MaxCategoryBytes = 16;
        public const int MaxLeadDays = 365;

        private static readonly Regex RuleRegex = new(
            @"^(weekly:(sun|mon|tue|wed|thu|fri|sat)|monthly:(3[01]|[12][0-9]|[1-9])|yearly:(1[0-2]|[1-9])-(3[01]|[12][0-9]|[1-9]))$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>Trims, sorts, de-duplicates and rejects anything the device cannot draw.</summary>
        public static void Normalize(TodoItem item)
        {
            item.Name = (item.Name ?? string.Empty).Trim();
            item.Category = (item.Category ?? string.Empty).Trim();

            if (string.IsNullOrEmpty(item.Name))
            {
                throw new TodoValidationException("name is required");
            }

            EnsureBytes("name", item.Name, MaxNameBytes);
            EnsureBytes("category", item.Category, MaxCategoryBytes);

            if (item.LeadDays < 0 || item.LeadDays > MaxLeadDays)
            {
                throw new TodoValidationException($"lead_days must be between 0 and {MaxLeadDays}");
            }

            var dates = new List<DateOnly>();
            foreach (var raw in item.Dates ?? new List<string>())
            {
                var date = TodoRules.ParseDate(raw);
                if (date is null)
                {
                    throw new TodoValidationException($"invalid date '{raw}', expected {TodoRules.DateFormat}");
                }

                if (!dates.Contains(date.Value))
                {
                    dates.Add(date.Value);
                }
            }

            var repeats = new List<string>();
            foreach (var raw in item.Repeat ?? new List<string>())
            {
                var rule = (raw ?? string.Empty).Trim().ToLowerInvariant();
                if (!RuleRegex.IsMatch(rule))
                {
                    throw new TodoValidationException(
                        $"invalid repeat rule '{raw}', expected weekly:mon, monthly:15 or yearly:11-02");
                }

                if (!repeats.Contains(rule))
                {
                    repeats.Add(rule);
                }
            }

            if (dates.Count > 0 && repeats.Count > 0)
            {
                throw new TodoValidationException("dates and repeat are mutually exclusive");
            }

            if (dates.Count == 0 && repeats.Count == 0)
            {
                throw new TodoValidationException("either dates or repeat is required");
            }

            if (dates.Count > MaxDates)
            {
                throw new TodoValidationException($"at most {MaxDates} dates are allowed");
            }

            if (repeats.Count > MaxRepeats)
            {
                throw new TodoValidationException($"at most {MaxRepeats} repeat rules are allowed");
            }

            dates.Sort();
            item.Dates = dates.Select(TodoRules.FormatDate).ToList();
            item.Repeat = repeats;
        }

        public static void EnsureDate(string? value)
        {
            if (TodoRules.ParseDate(value) is null)
            {
                throw new TodoValidationException($"invalid date '{value}', expected {TodoRules.DateFormat}");
            }
        }

        private static void EnsureBytes(string field, string value, int max)
        {
            var bytes = Encoding.UTF8.GetByteCount(value);
            if (bytes > max)
            {
                throw new TodoValidationException($"{field} is {bytes} bytes, the maximum is {max}");
            }
        }
    }
}
