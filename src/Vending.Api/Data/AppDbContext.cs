using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Vending.Api.Data;

namespace Vending.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Country> Countries => Set<Country>();
    public DbSet<Manufacturer> Manufacturers => Set<Manufacturer>();
    public DbSet<MachineType> MachineTypes => Set<MachineType>();
    public DbSet<MachineStatus> MachineStatuses => Set<MachineStatus>();
    public DbSet<ConnectionType> ConnectionTypes => Set<ConnectionType>();
    public DbSet<Provider> Providers => Set<Provider>();
    public DbSet<MachineModel> MachineModels => Set<MachineModel>();
    public DbSet<Modem> Modems => Set<Modem>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<EngineerSkill> EngineerSkills => Set<EngineerSkill>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<VendingMachine> Machines => Set<VendingMachine>();
    public DbSet<EquipmentType> EquipmentTypes => Set<EquipmentType>();
    public DbSet<MachineEquipment> MachineEquipment => Set<MachineEquipment>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<MachineInventory> Inventory => Set<MachineInventory>();
    public DbSet<PaymentMethod> PaymentMethods => Set<PaymentMethod>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<ServiceRecord> ServiceRecords => Set<ServiceRecord>();
    public DbSet<MachineEvent> Events => Set<MachineEvent>();
    public DbSet<MachineStatusHistory> StatusHistory => Set<MachineStatusHistory>();
    public DbSet<CashCollection> CashCollections => Set<CashCollection>();
    public DbSet<MachineTelemetry> Telemetry => Set<MachineTelemetry>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<TmcCategory> TmcCategories => Set<TmcCategory>();
    public DbSet<TmcItem> TmcItems => Set<TmcItem>();
    public DbSet<TmcMovement> TmcMovements => Set<TmcMovement>();
    public DbSet<News> News => Set<News>();
    public DbSet<WorkOrderType> WorkOrderTypes => Set<WorkOrderType>();
    public DbSet<WorkOrderStatus> WorkOrderStatuses => Set<WorkOrderStatus>();
    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();
    public DbSet<WorkOrderStatusHistory> WorkOrderHistory => Set<WorkOrderStatusHistory>();
    public DbSet<InspectionProtocol> Protocols => Set<InspectionProtocol>();
    public DbSet<Note> Notes => Set<Note>();
    public DbSet<NoteAttachment> NoteAttachments => Set<NoteAttachment>();

    public DbSet<MachineDetailView> MachineDetails => Set<MachineDetailView>();
    public DbSet<ProductPropensityView> ProductPropensity => Set<ProductPropensityView>();
    public DbSet<InventoryStatusView> InventoryStatus => Set<InventoryStatusView>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Имя таблицы = имя класса в snake_case (app_user, vending_machine, ...)
        foreach (var et in b.Model.GetEntityTypes())
        {
            if (et.ClrType.Name.EndsWith("View")) continue;
            et.SetTableName(Regex.Replace(et.ClrType.Name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant());
        }

        // Столбцы типа date (в модели - DateTime)
        foreach (var et in b.Model.GetEntityTypes())
            foreach (var p in et.GetProperties())
                if ((p.ClrType == typeof(DateTime) || p.ClrType == typeof(DateTime?))
                    && (p.Name.EndsWith("Date") || p.Name == "InstalledAt"))
                    p.SetColumnType("date");

        b.Entity<EngineerSkill>().HasKey(x => new { x.UserId, x.ModelId });
        b.Entity<MachineEquipment>().HasKey(x => new { x.MachineId, x.EquipmentTypeId });
        b.Entity<MachineInventory>().HasKey(x => new { x.MachineId, x.ProductId });

        // Первичные ключи, имена которых отличаются от соглашения EF Core (<Тип>Id)
        (Type Type, string Key)[] keys =
        [
            (typeof(MachineModel), "ModelId"), (typeof(MachineStatus), "StatusId"), (typeof(UserRole), "RoleId"),
            (typeof(AppUser), "UserId"), (typeof(VendingMachine), "MachineId"), (typeof(Sale), "SaleId"),
            (typeof(ServiceRecord), "ServiceId"), (typeof(MachineEvent), "EventId"), (typeof(CashCollection), "CollectionId"),
            (typeof(TmcCategory), "CategoryId"), (typeof(TmcItem), "ItemId"), (typeof(TmcMovement), "MovementId"),
            (typeof(News), "NewsId"), (typeof(WorkOrderType), "TypeId"), (typeof(WorkOrderStatus), "StatusId"),
            (typeof(InspectionProtocol), "ProtocolId"), (typeof(Note), "NoteId"), (typeof(NoteAttachment), "AttachmentId"),
            (typeof(MachineStatusHistory), "HistoryId"), (typeof(WorkOrderStatusHistory), "HistoryId"),
            (typeof(RefreshToken), "TokenId"), (typeof(MachineTelemetry), "TelemetryId"), (typeof(Notification), "NotificationId")
        ];
        foreach (var (type, key) in keys) b.Entity(type).HasKey(key);

        b.Entity<AppUser>().Ignore(x => x.Skills);
        b.Entity<AppUser>().HasMany(x => x.Skills).WithOne().HasForeignKey(x => x.UserId);
        b.Entity<Note>().Ignore(x => x.Attachments);
        b.Entity<Note>().HasMany(x => x.Attachments).WithOne().HasForeignKey(x => x.NoteId);

        b.Entity<MachineModel>().HasOne(x => x.Manufacturer).WithMany().HasForeignKey(x => x.ManufacturerId);
        b.Entity<MachineModel>().HasOne(x => x.Country).WithMany().HasForeignKey(x => x.CountryId);
        b.Entity<MachineModel>().HasOne(x => x.MachineType).WithMany().HasForeignKey(x => x.MachineTypeId);
        b.Entity<Modem>().HasOne(x => x.Provider).WithMany().HasForeignKey(x => x.ProviderId);
        b.Entity<AppUser>().HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId);
        b.Entity<AppUser>().HasOne(x => x.Role).WithMany().HasForeignKey(x => x.RoleId);

        // Столбец рассчитывается триггером БД: приложение его только читает
        b.Entity<VendingMachine>().Property(x => x.NextVerificationDate).ValueGeneratedOnAddOrUpdate();

        b.Entity<MachineTelemetry>().Property(x => x.Loading).HasColumnType("jsonb");
        b.Entity<MachineTelemetry>().Property(x => x.Statuses).HasColumnType("jsonb");
        b.Entity<InspectionProtocol>().Property(x => x.Checklist).HasColumnType("jsonb");
        b.Entity<InspectionProtocol>().Property(x => x.Photos).HasColumnType("jsonb");

        b.Entity<MachineDetailView>().HasNoKey().ToView("v_machine_details");
        b.Entity<ProductPropensityView>().HasNoKey().ToView("v_product_sales_propensity");
        b.Entity<InventoryStatusView>().HasNoKey().ToView("v_machine_inventory_status");

        // Столбцы представлений: sold_last_30_days, revenue_last_30_days и т.п.
        foreach (var et in b.Model.GetEntityTypes().Where(e => e.ClrType.Name.EndsWith("View")))
            foreach (var p in et.GetProperties())
                p.SetColumnName(Regex.Replace(Regex.Replace(p.Name, "([a-z0-9])([A-Z])", "$1_$2"), "([A-Za-z])([0-9])", "$1_$2").ToLowerInvariant());

        // Точность денежных полей
        foreach (var et in b.Model.GetEntityTypes())
            foreach (var p in et.GetProperties())
                if (p.ClrType == typeof(decimal) || p.ClrType == typeof(decimal?))
                    p.SetPrecision(14);
    }
}
