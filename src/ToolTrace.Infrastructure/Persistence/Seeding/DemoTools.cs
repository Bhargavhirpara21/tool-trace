using System.Globalization;
using ToolTrace.Domain.Tools;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>
/// The 33 demo tools: six of each cutting type and three others, every status represented. Inserted in this order, so on
/// a fresh database EM-0001 gets Id 1 … OT-0003 gets Id 33. Worn tools have <c>CurrentWear ≥ MaxWearLimit</c> (FR-2.4).
/// </summary>
internal static class DemoTools
{
    public static List<Tool> Create() =>
    [
        Tool("EM-0001", "Solid carbide end mill 10 mm 4F", ToolType.EndMill, 10.000m, "TiAlN", 0.300m, 0.120m, ToolStatus.InUse, "A-01"),
        Tool("EM-0002", "Solid carbide end mill 12 mm 3F", ToolType.EndMill, 12.000m, "AlTiN", 0.300m, 0.085m, ToolStatus.InUse, "A-02"),
        Tool("EM-0003", "Solid carbide end mill 6 mm 4F", ToolType.EndMill, 6.000m, "TiAlN", 0.300m, 0.040m, ToolStatus.Available, "A-03"),
        Tool("EM-0004", "Roughing end mill 16 mm 4F", ToolType.EndMill, 16.000m, "AlCrN", 0.300m, 0.210m, ToolStatus.InUse, "A-04"),
        Tool("EM-0005", "Ball nose end mill 8 mm 2F", ToolType.EndMill, 8.000m, "TiAlN", 0.300m, 0.310m, ToolStatus.Worn, "A-05"),
        Tool("EM-0006", "HSS end mill 20 mm 4F", ToolType.EndMill, 20.000m, null, 0.300m, 0.180m, ToolStatus.Retired, "A-06"),

        Tool("DR-0001", "Carbide drill 8.5 mm 5xD", ToolType.Drill, 8.500m, "TiN", 0.250m, 0.060m, ToolStatus.InUse, "B-01"),
        Tool("DR-0002", "Carbide drill 6.8 mm 3xD", ToolType.Drill, 6.800m, "TiAlN", 0.250m, 0.110m, ToolStatus.InUse, "B-02"),
        Tool("DR-0003", "Carbide drill 10.2 mm 5xD", ToolType.Drill, 10.200m, "TiN", 0.250m, 0.000m, ToolStatus.Available, "B-03"),
        Tool("DR-0004", "Carbide drill 5 mm 8xD", ToolType.Drill, 5.000m, "TiAlN", 0.250m, 0.262m, ToolStatus.Worn, "B-04"),
        Tool("DR-0005", "HSS-Co drill 12 mm", ToolType.Drill, 12.000m, null, 0.250m, 0.030m, ToolStatus.Available, "B-05"),
        Tool("DR-0006", "Carbide micro drill 3.3 mm", ToolType.Drill, 3.300m, "TiN", 0.250m, 0.150m, ToolStatus.Retired, "B-06"),

        Tool("IN-0001", "Turning insert CNMG 120408", ToolType.Insert, 12.700m, "CVD", 0.200m, 0.075m, ToolStatus.InUse, "C-01"),
        Tool("IN-0002", "Turning insert DNMG 150608", ToolType.Insert, 12.700m, "PVD", 0.200m, 0.140m, ToolStatus.InUse, "C-02"),
        Tool("IN-0003", "Turning insert VBMT 160404", ToolType.Insert, 9.525m, "CVD", 0.200m, 0.000m, ToolStatus.Available, "C-03"),
        Tool("IN-0004", "Milling insert SEKT 1204", ToolType.Insert, 12.700m, "CVD", 0.200m, 0.020m, ToolStatus.Available, "C-04"),
        Tool("IN-0005", "Turning insert TNMG 160408", ToolType.Insert, 9.525m, "PVD", 0.200m, 0.205m, ToolStatus.Worn, "C-05"),
        Tool("IN-0006", "Milling insert RPMT 1605", ToolType.Insert, 15.875m, "CVD", 0.200m, 0.000m, ToolStatus.Available, "C-06"),

        Tool("RM-0001", "Carbide reamer 10 mm H7", ToolType.Reamer, 10.000m, null, 0.050m, 0.012m, ToolStatus.InUse, "D-01"),
        Tool("RM-0002", "Carbide reamer 8 mm H7", ToolType.Reamer, 8.000m, null, 0.050m, 0.008m, ToolStatus.Available, "D-02"),
        Tool("RM-0003", "Carbide reamer 12 mm H7", ToolType.Reamer, 12.000m, "TiN", 0.050m, 0.000m, ToolStatus.Available, "D-03"),
        Tool("RM-0004", "HSS reamer 6 mm H7", ToolType.Reamer, 6.000m, null, 0.050m, 0.030m, ToolStatus.Retired, "D-04"),
        Tool("RM-0005", "Carbide reamer 16 mm H7", ToolType.Reamer, 16.000m, "TiN", 0.050m, 0.021m, ToolStatus.InUse, "D-05"),
        Tool("RM-0006", "Carbide reamer 5 mm H7", ToolType.Reamer, 5.000m, null, 0.050m, 0.005m, ToolStatus.Available, "D-06"),

        Tool("TP-0001", "Machine tap M8 spiral flute", ToolType.Tap, 8.000m, "TiN", 0.100m, 0.030m, ToolStatus.InUse, "E-01"),
        Tool("TP-0002", "Machine tap M6 spiral point", ToolType.Tap, 6.000m, "TiN", 0.100m, 0.010m, ToolStatus.Available, "E-02"),
        Tool("TP-0003", "Machine tap M10 spiral flute", ToolType.Tap, 10.000m, "TiCN", 0.100m, 0.045m, ToolStatus.InUse, "E-03"),
        Tool("TP-0004", "Machine tap M12 spiral flute", ToolType.Tap, 12.000m, "TiN", 0.100m, 0.104m, ToolStatus.Worn, "E-04"),
        Tool("TP-0005", "Thread former M5", ToolType.Tap, 5.000m, "TiCN", 0.100m, 0.000m, ToolStatus.Available, "E-05"),
        Tool("TP-0006", "Machine tap M16 spiral point", ToolType.Tap, 16.000m, null, 0.100m, 0.015m, ToolStatus.Available, "E-06"),

        Tool("OT-0001", "Countersink 90° 16.5 mm", ToolType.Other, 16.500m, "TiN", 0.200m, 0.000m, ToolStatus.Available, "F-01"),
        Tool("OT-0002", "External turning tool PCLNR 2525M12", ToolType.Other, null, null, 0.200m, 0.000m, ToolStatus.Available, "F-02"),
        Tool("OT-0003", "Collet chuck ER32 HSK-A63", ToolType.Other, null, null, 0.020m, 0.000m, ToolStatus.Available, "F-03"),
    ];

    private static Tool Tool(string number, string name, ToolType type, decimal? diameterMm, string? coating,
        decimal maxWear, decimal currentWear, ToolStatus status, string bin) => new()
        {
            ToolNumber = number,
            Name = name,
            Type = type,
            DiameterMm = diameterMm,
            Coating = coating,
            MaxWearLimit = maxWear,
            CurrentWear = currentWear,
            Status = status,
            StorageBin = bin,

            // Invented names: the demo says nothing about a real manufacturer. Catalogue number and size, as suppliers do.
            Manufacturer = type == ToolType.Insert ? "Beispiel Hartmetall" : "Muster Werkzeuge",
            // Without a size there is none.
            ArticleNumber = diameterMm is null
                ? null
                : string.Create(CultureInfo.InvariantCulture, $"{1010 + (int)type * 100} {diameterMm:0.0##}"),
        };
}
