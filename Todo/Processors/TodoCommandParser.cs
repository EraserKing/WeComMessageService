using System.Globalization;
using System.Text.RegularExpressions;
using Todo.Models;
using Todo.Services;

namespace Todo.Processors
{
    public enum TodoAddParseStatus
    {
        NotAddCommand,
        Error,
        Ok,
    }

    public sealed class TodoAddParseResult
    {
        public TodoAddParseStatus Status { get; init; }
        public TodoItem? Item { get; init; }
        public string? Error { get; init; }
    }

    /// <summary>
    /// Parser for the WeCom "add todo" messages. The rules are deliberately small:
    ///
    ///   0120 0122 [lead] 内容       one-off / several dates (MMDD, nearest future date)
    ///   RW25 [lead] 内容            weekly: 1=Mon ... 7=Sun, compact digits
    ///   RM1 5 20 [lead] 内容        monthly days; a final single-digit token is the lead
    ///   RY 0130 0220 [lead] 内容    yearly: MMDD rules
    ///
    /// A lead day is one digit (0-9). For monthly commands write a final single-digit day
    /// with a leading zero (for example 03) when it is a day rather than the lead.
    /// </summary>
    public static class TodoCommandParser
    {
        private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);

        private static readonly string[] WeekdayRules =
        {
            "mon", "tue", "wed", "thu", "fri", "sat", "sun",
        };

        public static TodoAddParseResult ParseAdd(string? command, DateOnly today)
        {
            var text = (command ?? string.Empty).Trim();
            if (text.Length == 0)
            {
                return NotAdd();
            }

            if (text.StartsWith("RW", StringComparison.OrdinalIgnoreCase))
            {
                return ParseWeekly(text);
            }

            if (text.StartsWith("RM", StringComparison.OrdinalIgnoreCase))
            {
                return ParseMonthly(text);
            }

            if (text.StartsWith("RY", StringComparison.OrdinalIgnoreCase))
            {
                return ParseYearly(text);
            }

            var tokens = Tokenize(text);
            if (tokens.Length > 0 && IsFourDigits(tokens[0]))
            {
                return ParseDates(tokens, today);
            }

            return NotAdd();
        }

        private static TodoAddParseResult ParseDates(string[] tokens, DateOnly today)
        {
            var i = 0;
            var dates = new List<string>();

            while (i < tokens.Length && IsFourDigits(tokens[i]))
            {
                if (!TryResolveNearestDate(tokens[i], today, out var date, out var error))
                {
                    return Error(error);
                }

                dates.Add(TodoRules.FormatDate(date));
                i++;
            }

            if (dates.Count == 0)
            {
                return Error("缺少日期，格式如 0120 0122");
            }

            var lead = 0;
            if (i < tokens.Length && IsSingleDigit(tokens[i]))
            {
                lead = tokens[i][0] - '0';
                i++;
            }

            var content = string.Join(" ", tokens.Skip(i));
            if (content.Length == 0)
            {
                return Error("缺少待办内容");
            }

            return Ok(new TodoItem { Name = content, Dates = dates, LeadDays = lead });
        }

        private static TodoAddParseResult ParseWeekly(string text)
        {
            var tokens = TokenizeAfterPrefix(text, 2);
            if (tokens.Length == 0)
            {
                return Error("RW 后面缺少星期编号（1=周一 … 7=周日），例如 RW25");
            }

            var weekdayText = tokens[0];
            if (weekdayText.Any(c => c < '1' || c > '7'))
            {
                return Error("星期编号只能是 1-7，例如 RW25 表示周二、周五");
            }

            var rules = new List<string>();
            foreach (var c in weekdayText)
            {
                var rule = "weekly:" + WeekdayRules[c - '1'];
                if (!rules.Contains(rule))
                {
                    rules.Add(rule);
                }
            }

            var i = 1;
            var lead = 0;
            if (i < tokens.Length && IsSingleDigit(tokens[i]))
            {
                lead = tokens[i][0] - '0';
                i++;
            }

            var content = string.Join(" ", tokens.Skip(i));
            if (content.Length == 0)
            {
                return Error("缺少待办内容");
            }

            return Ok(new TodoItem { Name = content, Repeat = rules, LeadDays = lead });
        }

        private static TodoAddParseResult ParseMonthly(string text)
        {
            var tokens = TokenizeAfterPrefix(text, 2);
            if (tokens.Length == 0)
            {
                return Error("RM 后面缺少日期，例如 RM1 5 20 内容");
            }

            var numeric = new List<string>();
            var i = 0;
            while (i < tokens.Length && IsDigits(tokens[i]) && tokens[i].Length <= 2)
            {
                numeric.Add(tokens[i]);
                i++;
            }

            if (numeric.Count == 0)
            {
                return Error("RM 后面缺少日期，例如 RM1 5 20 内容");
            }

            var hasContent = i < tokens.Length;
            var lead = 0;
            var dayTokens = numeric;
            if (hasContent && numeric.Count > 1 && numeric[^1].Length == 1)
            {
                lead = numeric[^1][0] - '0';
                dayTokens = numeric.GetRange(0, numeric.Count - 1);
            }

            var rules = new List<string>();
            foreach (var token in dayTokens)
            {
                var day = int.Parse(token, NumberStyles.None, CultureInfo.InvariantCulture);
                if (day < 1 || day > 31)
                {
                    return Error($"无效的每月日期“{token}”，只能是 1-31");
                }

                var rule = $"monthly:{day}";
                if (!rules.Contains(rule))
                {
                    rules.Add(rule);
                }
            }

            var content = string.Join(" ", tokens.Skip(i));
            if (content.Length == 0)
            {
                return Error("缺少待办内容；单个数字的提前天数请写在内容前面");
            }

            if (rules.Count == 0)
            {
                return Error("RM 后面至少需要一个 1-31 的日期");
            }

            return Ok(new TodoItem { Name = content, Repeat = rules, LeadDays = lead });
        }

        private static TodoAddParseResult ParseYearly(string text)
        {
            var tokens = TokenizeAfterPrefix(text, 2);
            if (tokens.Length == 0)
            {
                return Error("RY 后面缺少年月日，例如 RY 0130 0220 内容");
            }

            var i = 0;
            var rules = new List<string>();
            while (i < tokens.Length && IsFourDigits(tokens[i]))
            {
                if (!TryParseMonthDay(tokens[i], out var month, out var day, out var error))
                {
                    return Error(error);
                }

                var rule = $"yearly:{month}-{day:00}";
                if (!rules.Contains(rule))
                {
                    rules.Add(rule);
                }

                i++;
            }

            if (rules.Count == 0)
            {
                return Error("RY 后面缺少日期，格式如 RY 0130 0220 内容");
            }

            var lead = 0;
            if (i < tokens.Length && IsSingleDigit(tokens[i]))
            {
                lead = tokens[i][0] - '0';
                i++;
            }

            var content = string.Join(" ", tokens.Skip(i));
            if (content.Length == 0)
            {
                return Error("缺少待办内容");
            }

            return Ok(new TodoItem { Name = content, Repeat = rules, LeadDays = lead });
        }

        private static bool TryResolveNearestDate(string mmdd, DateOnly today,
            out DateOnly result, out string error)
        {
            result = default;
            if (!TryParseMonthDay(mmdd, out var month, out var day, out error))
            {
                return false;
            }

            /* 0229 这类日期要找下一个存在的年份；其他日期最多跨一年。 */
            for (var year = today.Year; year <= today.Year + 8; year++)
            {
                if (day > DateTime.DaysInMonth(year, month))
                {
                    continue;
                }

                var candidate = new DateOnly(year, month, day);
                if (candidate >= today)
                {
                    result = candidate;
                    return true;
                }
            }

            error = $"无效日期“{mmdd}”";
            return false;
        }

        private static bool TryParseMonthDay(string mmdd, out int month, out int day,
            out string error)
        {
            month = 0;
            day = 0;
            error = string.Empty;

            if (!IsFourDigits(mmdd)
                || !int.TryParse(mmdd.AsSpan(0, 2), NumberStyles.None, CultureInfo.InvariantCulture, out month)
                || !int.TryParse(mmdd.AsSpan(2, 2), NumberStyles.None, CultureInfo.InvariantCulture, out day)
                || month < 1 || month > 12
                || day < 1 || day > DateTime.DaysInMonth(2024, month))
            {
                error = $"无效日期“{mmdd}”，应为 4 位月日，如 0120";
                return false;
            }

            return true;
        }

        private static string[] Tokenize(string text) =>
            Whitespace.Split(text.Trim()).Where(token => token.Length > 0).ToArray();

        private static string[] TokenizeAfterPrefix(string text, int prefixLength) =>
            Tokenize(text[prefixLength..]);

        private static bool IsDigits(string value) =>
            value.Length > 0 && value.All(char.IsAsciiDigit);

        private static bool IsFourDigits(string value) =>
            value.Length == 4 && IsDigits(value);

        private static bool IsSingleDigit(string value) =>
            value.Length == 1 && char.IsAsciiDigit(value[0]);

        private static TodoAddParseResult NotAdd() =>
            new() { Status = TodoAddParseStatus.NotAddCommand };

        private static TodoAddParseResult Error(string message) =>
            new() { Status = TodoAddParseStatus.Error, Error = message };

        private static TodoAddParseResult Ok(TodoItem item) =>
            new() { Status = TodoAddParseStatus.Ok, Item = item };
    }
}
