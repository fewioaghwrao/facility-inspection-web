namespace FacilityInspection.Domain.Inspections;

/// <summary>DBには文字列（varchar(24)）で保存する（詳細設計書 4.12）。</summary>
public enum PhotoStorageState
{
    Staging = 1,
    Ready = 2,
    PendingDelete = 3,
}
