namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>Row counts of the domain tables, logged after seeding.</summary>
public sealed record SeedCounts(
    int Machines,
    int Tools,
    int ToolAssignments,
    int OpenToolAssignments,
    int ProductionOrders,
    int InspectionRecords,
    int Documents,
    int AuditEntries);
