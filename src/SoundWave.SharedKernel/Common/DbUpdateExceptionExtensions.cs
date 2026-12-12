using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace SoundWave.SharedKernel.Common;

public static class DbUpdateExceptionExtensions
{
    private const int SqlServerCannotInsertDuplicateKeyRowError = 2601;
    private const int SqlServerViolationOfUniqueKeyConstraintError = 2627;

    public static bool IsUniqueConstraintViolation(this DbUpdateException exception)
    {
        return exception.InnerException is SqlException
        {
            Number: SqlServerCannotInsertDuplicateKeyRowError or SqlServerViolationOfUniqueKeyConstraintError
        };
    }
}
