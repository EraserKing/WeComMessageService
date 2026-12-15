using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Todo.Models;
using Todo.Models.Configurations;
using Todo.Services;
using WeComCommon.Models;
using WeComCommon.Processors.Interfaces;
using WeComCommon.Services;

namespace Todo.Processors
{
    /// <summary>
    /// WeCom side of the todo list. The full editor is the web page; the chat commands are the
    /// two things worth doing from a phone: look at the list, and tick one off.
    /// </summary>
    public class TodoProcessor : IProcessor
    {
        private static readonly string[] ListCommands = { "待办", "todo", "list" };

        private static readonly Regex CompleteRegex = new(
            @"^(?:完成|done)\s+(\d+)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private readonly TodoService TodoService;
        private readonly TodoServiceConfiguration Configuration;

        public TodoProcessor(TodoService todoService, IOptions<TodoServiceConfiguration> options)
        {
            TodoService = todoService;
            Configuration = options.Value;
        }

        public ulong GetProcessorAgentId() => Configuration.AgentId;

        public Task<WeComInstanceReply> ReplyMessageAsync(WeComReceiveMessage receiveMessage, WeComService weComService)
        {
            var command = receiveMessage.Content?.Trim() ?? string.Empty;

            if (ListCommands.Any(candidate => string.Equals(candidate, command, StringComparison.OrdinalIgnoreCase)))
            {
                weComService.RunInBackground(receiveMessage, async () =>
                {
                    var text = await BuildListAsync();
                    await weComService.SendMessageAsync(WeComRegularMessage.CreateTextMessage(
                        receiveMessage.AgentID, receiveMessage.FromUserName, text));
                });

                return Task.FromResult<WeComInstanceReply>(null!);
            }

            var match = CompleteRegex.Match(command);
            if (match.Success && int.TryParse(match.Groups[1].Value, out var index))
            {
                weComService.RunInBackground(receiveMessage, async () =>
                {
                    var text = await CompleteByIndexAsync(index);
                    await weComService.SendMessageAsync(WeComRegularMessage.CreateTextMessage(
                        receiveMessage.AgentID, receiveMessage.FromUserName, text));
                });

                return Task.FromResult<WeComInstanceReply>(null!);
            }

            return Task.FromResult(WeComInstanceReply.Create(
                receiveMessage.ToUserName,
                receiveMessage.FromUserName,
                string.Join(Environment.NewLine, new[]
                {
                    "有效的命令为：",
                    "待办：列出所有待办事项",
                    "完成 {编号}：完成该事项的下一个日期",
                })));
        }

        private async Task<string> BuildListAsync()
        {
            var items = await TodoService.ListAsync();
            if (items.Count == 0)
            {
                return "没有待办事项。";
            }

            var today = TodoClock.Today();
            var builder = new StringBuilder();
            builder.Append($"待办（{items.Count}）");

            for (var index = 0; index < items.Count; index++)
            {
                var item = items[index];
                var date = TodoRules.DateLabel(item, today);
                var next = TodoRules.NextDate(item, today);
                var expired = next.HasValue && next.Value < today ? "（已过期）" : string.Empty;
                var category = string.IsNullOrEmpty(item.Category) ? string.Empty : $" · {item.Category}";

                builder.Append(Environment.NewLine);
                builder.Append($"{index + 1}. {date} {item.Name}{category}{expired}");
            }

            return builder.ToString();
        }

        private async Task<string> CompleteByIndexAsync(int index)
        {
            var items = await TodoService.ListAsync();
            if (index < 1 || index > items.Count)
            {
                return items.Count == 0
                    ? "没有待办事项。"
                    : $"编号超出范围，当前共有 {items.Count} 项。";
            }

            var item = items[index - 1];
            if (item.Repeat.Count > 0)
            {
                return $"「{item.Name}」是重复任务，没有可以完成的日期。";
            }

            var today = TodoClock.Today();
            var date = TodoRules.NextDate(item, today);
            if (date is null)
            {
                return $"「{item.Name}」没有日期。";
            }

            var result = await TodoService.CompleteAsync(item.Id, TodoRules.FormatDate(date.Value));
            var label = $"{date.Value.Month}/{date.Value.Day} {item.Name}";

            return result switch
            {
                TodoCompletionResult.Deleted => $"已完成并删除：{label}",
                TodoCompletionResult.Completed => $"已完成：{label}",
                TodoCompletionResult.NotFound => "该事项已不存在。",
                TodoCompletionResult.Recurring => $"「{item.Name}」是重复任务，没有可以完成的日期。",
                _ => $"「{item.Name}」在 {TodoRules.FormatDate(date.Value)} 没有安排。",
            };
        }
    }
}
