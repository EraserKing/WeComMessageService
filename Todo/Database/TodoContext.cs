using Microsoft.EntityFrameworkCore;
using Todo.Models;

namespace Todo.Database
{
    public class TodoContext : DbContext
    {
        public TodoContext(DbContextOptions<TodoContext> options) : base(options)
        {
        }

        public DbSet<TodoItem> Items { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.HasDefaultContainer("Todos");
            modelBuilder.Entity<TodoItem>().ToContainer("Todos");
            modelBuilder.Entity<TodoItem>().HasPartitionKey(x => x.Id);
        }
    }
}
