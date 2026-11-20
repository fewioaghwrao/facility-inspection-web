using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FacilityInspection.Infrastructure.Persistence;

public enum DbErrorKind
{
    Unknown,
    UniqueViolation,
    ForeignKeyViolation,
    CheckViolation,
}

/// <summary>PostgreSQL のエラーを分類する。SQL・接続情報は外部へ出さない（詳細設計書 13.1）。</summary>
public static class PostgresErrorClassifier
{
    public static (DbErrorKind Kind, string? ConstraintName) Classify(DbUpdateException exception)
    {
        if (exception.InnerException is not PostgresException pg)
        {
            return (DbErrorKind.Unknown, null);
        }

        var kind = pg.SqlState switch
        {
            PostgresErrorCodes.UniqueViolation => DbErrorKind.UniqueViolation,
            PostgresErrorCodes.ForeignKeyViolation => DbErrorKind.ForeignKeyViolation,
            PostgresErrorCodes.CheckViolation => DbErrorKind.CheckViolation,
            _ => DbErrorKind.Unknown,
        };
        return (kind, pg.ConstraintName);
    }
}
