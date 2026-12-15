namespace Todo.Models.Configurations
{
    public class TodoServiceConfiguration
    {
        /// <summary>WeCom agent ID that routes inbound messages to the todo processor.</summary>
        public ulong AgentId { get; set; } = 1000018;
    }
}
