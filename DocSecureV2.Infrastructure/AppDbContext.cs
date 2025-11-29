using DocSecureV2.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace DocSecureV2.Infrastructure
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        // Khai báo các bảng
        public DbSet<User> Users { get; set; }
        public DbSet<Department> Departments { get; set; }
        public DbSet<Document> Documents { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Index cho Email (để login nhanh)
            modelBuilder.Entity<User>()
                .HasIndex(u => u.Email)
                .IsUnique();

            // Index cho Mã phòng ban
            modelBuilder.Entity<Department>()
                .HasIndex(d => d.Code)
                .IsUnique();
        }
    }
}