namespace FacilityInspection.Domain.AuditLogs;

/// <summary>
/// 詳細設計書 3.2 の値を継承し、Web版で追加した操作（12～16, 32）を割り当てた。値は永続化されるため変更しない。
/// </summary>
public enum AuditActionType : short
{
    Create = 1,
    Update = 2,
    Delete = 3,
    Cancel = 4,
    InspectionStart = 10,
    InspectionComplete = 11,
    DraftSave = 12,
    PhotoAdded = 13,
    PhotoDeleted = 14,
    InspectionResume = 15,
    InspectionStartCancel = 16,
    Approve = 20,
    ReturnForCorrection = 21,
    Login = 30,
    Logout = 31,
    LoginFailed = 32,
    Backup = 40,
    Restore = 41,
}
