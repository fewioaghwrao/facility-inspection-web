namespace FacilityInspection.Domain.AuditLogs;

public enum AuditEntityType : short
{
    Inspection = 1,
    InspectionSchedule = 2,
    Equipment = 3,
    InspectionTemplate = 4,
    Operator = 5,
    InspectionPhoto = 6,
    FactorySite = 7,
    Location = 8,
    Database = 90,
    System = 99,
}
