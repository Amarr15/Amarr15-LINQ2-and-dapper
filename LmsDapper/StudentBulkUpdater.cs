using System.Data;
using Microsoft.Data.SqlClient;
using RepoDb;

namespace LmsDapper;

internal static class StudentBulkUpdater
{
    public static void Initialize()
    {
        GlobalConfiguration.Setup().UseSqlServer();
    }

    public static Task<int> BulkUpdateStudentsAsync(
        SqlConnection connection,
        string tableName,
        IReadOnlyList<StudentProfileUpdate> entities,
        SqlTransaction transaction,
        int batchSize = 5000,
        int bulkCopyTimeout = 300)
    {
        var table = new DataTable();
        table.Columns.Add("StudentNumber", typeof(string));
        table.Columns.Add("CurrentGpa", typeof(decimal));
        table.Columns.Add("EmergencyContactPhone", typeof(string));

        table.BeginLoadData();
        foreach (var student in entities)
        {
            table.Rows.Add(
                student.StudentNumber,
                student.CurrentGpa.HasValue ? student.CurrentGpa.Value : DBNull.Value,
                student.EmergencyContactPhone is not null ? student.EmergencyContactPhone : DBNull.Value);
        }
        table.EndLoadData();

        return connection.BulkUpdateAsync(
            tableName: tableName,
            table: table,
            qualifiers: Field.From("StudentNumber"),
            batchSize: batchSize,
            transaction: transaction,
            bulkCopyTimeout: bulkCopyTimeout);
    }
}

internal sealed class StudentProfileUpdate
{
    public string StudentNumber { get; set; } = "";
    public decimal? CurrentGpa { get; set; }
    public string? EmergencyContactPhone { get; set; }
}
