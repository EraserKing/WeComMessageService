namespace Todo.Services
{
    /// <summary>
    /// The service stores bare dates, so "today" only matters when ordering items and when
    /// deciding which date a WeCom command should complete. The container runs in UTC, the user
    /// does not, so the zone is resolved explicitly instead of relying on the machine.
    /// </summary>
    public static class TodoClock
    {
        private static readonly TimeZoneInfo Zone = ResolveZone();

        public static DateOnly Today() =>
            DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zone).DateTime);

        private static TimeZoneInfo ResolveZone()
        {
            foreach (var id in new[] { "Asia/Shanghai", "China Standard Time" })
            {
                try
                {
                    return TimeZoneInfo.FindSystemTimeZoneById(id);
                }
                catch (TimeZoneNotFoundException)
                {
                }
                catch (InvalidTimeZoneException)
                {
                }
            }

            return TimeZoneInfo.CreateCustomTimeZone("CST+8", TimeSpan.FromHours(8), "China", "China");
        }
    }
}
