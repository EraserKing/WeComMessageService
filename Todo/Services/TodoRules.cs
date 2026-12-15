using System.Globalization;
using Todo.Models;

namespace Todo.Services
{
    /// <summary>
    /// Recurrence rules and dates. The semantics mirror the e-ink firmware exactly: a rule
    /// resolves to the first occurrence on or after <c>from</c>, weekly rules are anchored on a
    /// weekday, monthly rules clamp to the last day of short months, yearly rules are anchored on
    /// a month and day.
    /// </summary>
    public static class TodoRules
    {
        public const string DateFormat = "yyyy-MM-dd";

        private static readonly string[] Weekdays = { "sun", "mon", "tue", "wed", "thu", "fri", "sat" };

        private static readonly string[] WeekdayLabels = { "日", "一", "二", "三", "四", "五", "六" };

        public static TodoKind KindOf(TodoItem item)
        {
            if (item.Repeat.Count > 0)
            {
                return TodoKind.Recurring;
            }

            return item.Dates.Count > 1 ? TodoKind.Several : TodoKind.Once;
        }

        public static DateOnly? ParseDate(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            return DateOnly.TryParseExact(value, DateFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date)
                ? date
                : null;
        }

        public static string FormatDate(DateOnly date) => date.ToString(DateFormat, CultureInfo.InvariantCulture);

        /// <summary>First occurrence of the rule on or after <paramref name="from"/>.</summary>
        public static DateOnly? NextOccurrence(string rule, DateOnly from)
        {
            var (kind, argument) = Split(rule);

            switch (kind)
            {
                case "weekly":
                {
                    var index = Array.IndexOf(Weekdays, argument);
                    if (index < 0)
                    {
                        return null;
                    }

                    var delta = ((index - (int)from.DayOfWeek) + 7) % 7;
                    return from.AddDays(delta);
                }

                case "monthly":
                {
                    if (!int.TryParse(argument, NumberStyles.None, CultureInfo.InvariantCulture, out var day)
                        || day < 1 || day > 31)
                    {
                        return null;
                    }

                    var year = from.Year;
                    var month = from.Month;
                    if (from.Day > day)
                    {
                        month++;
                        if (month > 12)
                        {
                            month = 1;
                            year++;
                        }
                    }

                    return new DateOnly(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));
                }

                case "yearly":
                {
                    var pieces = argument.Split('-');
                    if (pieces.Length != 2
                        || !int.TryParse(pieces[0], NumberStyles.None, CultureInfo.InvariantCulture, out var month)
                        || !int.TryParse(pieces[1], NumberStyles.None, CultureInfo.InvariantCulture, out var day)
                        || month < 1 || month > 12 || day < 1 || day > 31)
                    {
                        return null;
                    }

                    for (var year = from.Year; year <= from.Year + 1; year++)
                    {
                        var candidate = new DateOnly(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));
                        if (candidate >= from)
                        {
                            return candidate;
                        }
                    }

                    return null;
                }

                default:
                    return null;
            }
        }

        /// <summary>
        /// The date an item is ordered by: the next upcoming occurrence, or the oldest date when
        /// everything is already in the past.
        /// </summary>
        public static DateOnly? NextDate(TodoItem item, DateOnly from)
        {
            if (item.Repeat.Count > 0)
            {
                DateOnly? best = null;
                foreach (var rule in item.Repeat)
                {
                    var candidate = NextOccurrence(rule, from);
                    if (candidate.HasValue && (best is null || candidate.Value < best.Value))
                    {
                        best = candidate;
                    }
                }

                return best;
            }

            var dates = item.Dates
                .Select(ParseDate)
                .Where(date => date.HasValue)
                .Select(date => date!.Value)
                .ToList();

            if (dates.Count == 0)
            {
                return null;
            }

            var upcoming = dates.Where(date => date >= from).OrderBy(date => date).Cast<DateOnly?>().FirstOrDefault();
            return upcoming ?? dates.Min();
        }

        /// <summary>Label used in WeCom messages, e.g. <c>每周二/四</c> or <c>每月15、每年11-02</c>.</summary>
        public static string RepeatLabel(TodoItem item)
        {
            var weekly = new List<string>();
            var others = new List<string>();

            foreach (var rule in item.Repeat)
            {
                var (kind, argument) = Split(rule);
                switch (kind)
                {
                    case "weekly":
                    {
                        var index = Array.IndexOf(Weekdays, argument);
                        if (index >= 0)
                        {
                            weekly.Add(WeekdayLabels[index]);
                        }

                        break;
                    }
                    case "monthly":
                        others.Add($"每月{argument}");
                        break;
                    case "yearly":
                        others.Add($"每年{argument}");
                        break;
                }
            }

            var labels = new List<string>();
            if (weekly.Count > 0)
            {
                labels.Add($"每周{string.Join("/", weekly)}");
            }

            labels.AddRange(others);
            return string.Join("、", labels);
        }

        public static string DateLabel(TodoItem item, DateOnly from)
        {
            if (item.Repeat.Count > 0)
            {
                return RepeatLabel(item);
            }

            var dates = item.Dates.Select(ParseDate).Where(date => date.HasValue).Select(date => date!.Value).ToList();
            if (dates.Count == 0)
            {
                return "无日期";
            }

            var next = dates.Where(date => date >= from).OrderBy(date => date).Cast<DateOnly?>().FirstOrDefault()
                       ?? dates.Min();
            var text = $"{next.Month}/{next.Day}";
            return dates.Count > 1 ? $"{text} +{dates.Count - 1}" : text;
        }

        private static (string Kind, string Argument) Split(string rule)
        {
            var colon = rule.IndexOf(':');
            return colon < 0
                ? (rule.Trim().ToLowerInvariant(), string.Empty)
                : (rule[..colon].Trim().ToLowerInvariant(), rule[(colon + 1)..].Trim().ToLowerInvariant());
        }
    }
}
