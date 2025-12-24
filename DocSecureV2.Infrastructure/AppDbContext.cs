using DocSecureV2.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace DocSecureV2.Infrastructure
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        // --- CÁC BẢNG CŨ ---
        public DbSet<User> Users { get; set; }
        public DbSet<Department> Departments { get; set; }
        public DbSet<Document> Documents { get; set; }

        // --- CÁC BẢNG MỚI (BẮT BUỘC THÊM VÀO ĐÂY) ---
        public DbSet<DocumentFolder> DocumentFolders { get; set; }
        public DbSet<FolderAuditLog> FolderAuditLogs { get; set; }
        public DbSet<DocumentShare> DocumentShares { get; set; }
        // --------------------------------------------
        public DbSet<DocumentAuditLog> DocumentAuditLogs { get; set; }
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Index cho Email
            modelBuilder.Entity<User>()
                .HasIndex(u => u.Email)
                .IsUnique();

            // Index cho Mã phòng ban
            modelBuilder.Entity<Department>()
                .HasIndex(d => d.Code)
                .IsUnique();

            // --- CẤU HÌNH CHO KHO TÀI LIỆU ---
            // Đảm bảo Mã kho (Code) không được trùng nhau
            modelBuilder.Entity<DocumentFolder>()
                .HasIndex(f => f.Code)
                .IsUnique();
        }
    }
}