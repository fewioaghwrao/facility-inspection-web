namespace FacilityInspection.Domain.Inspections;

public enum InspectionStatus : short
{
    NotStarted = 1,
    InProgress = 2,
    Completed = 3,
    Returned = 4,
    Approved = 5,
}

/// <summary>要件定義書 5.2 の状態遷移表。</summary>
public static class InspectionStatusTransitions
{
    private static readonly Dictionary<InspectionStatus, InspectionStatus[]> Allowed = new()
    {
        [InspectionStatus.NotStarted] = [InspectionStatus.InProgress],
        [InspectionStatus.InProgress] = [InspectionStatus.Completed],
        [InspectionStatus.Completed] = [InspectionStatus.Approved, InspectionStatus.Returned],
        [InspectionStatus.Returned] = [InspectionStatus.InProgress],
        [InspectionStatus.Approved] = [],
    };

    public static bool CanTransition(InspectionStatus from, InspectionStatus to)
        => Allowed.TryGetValue(from, out var next) && next.Contains(to);
}
